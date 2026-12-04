using Brian.Dithering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class DitheringPass : ScriptableRenderPass
{
    private static readonly int _Grain_Params1 = Shader.PropertyToID("_Grain_Params1");
    private static readonly int _Grain_Params2 = Shader.PropertyToID("_Grain_Params2");
    private static readonly int _GrainTex      = Shader.PropertyToID("_GrainTex");
    private static readonly int _PatternTex = Shader.PropertyToID("_PatternTex");
    private static readonly int _PatternSize = Shader.PropertyToID("_PatternSize");
    private static readonly int _PaletteTex = Shader.PropertyToID("_PaletteTex");
    private static readonly int _PaletteHeight = Shader.PropertyToID("_PaletteHeight");
    private static readonly int _PaletteColorCount = Shader.PropertyToID("_PaletteColorCount");
    private static readonly int _InverseView = Shader.PropertyToID("_InverseView");
    private static readonly int _GrainScreenSize = Shader.PropertyToID("_GrainScreenSize");
    private static readonly int _GrainRotationOffset = Shader.PropertyToID("_GrainRotationOffset");
    private static readonly int _GrainPositionOffsetAtOneMeter = Shader.PropertyToID("_GrainPositionOffsetAtOneMeter");
    private static readonly int _GrainCrispTex = Shader.PropertyToID("_GrainCrispTex");
    private static readonly int _GrainTextureSize = Shader.PropertyToID("_GrainTextureSize");
    private static readonly int _GrainColored = Shader.PropertyToID("_GrainColored");
    private static readonly int _GrainSharpness = Shader.PropertyToID("_GrainSharpness");
    private static readonly int _GrainShowOnly = Shader.PropertyToID("_GrainShowOnly");
    private static readonly int _GrainFlowPhase = Shader.PropertyToID("_GrainFlowPhase");
    private static readonly int _GrainFlowJumpCountA = Shader.PropertyToID("_GrainFlowJumpCountA");
    private static readonly int _GrainFlowJumpCountB = Shader.PropertyToID("_GrainFlowJumpCountB");
    private static readonly int _GrainFlowNoiseTime = Shader.PropertyToID("_GrainFlowNoiseTime");
    private static readonly int _GrainFlowScale = Shader.PropertyToID("_GrainFlowScale");
    private static readonly int _GrainFlowSpeed = Shader.PropertyToID("_GrainFlowSpeed");
    private static readonly int _GrainFlowLifeSeconds = Shader.PropertyToID("_GrainFlowLifeSeconds");
    private static readonly int _GrainFlowSteps = Shader.PropertyToID("_GrainFlowSteps");

    private const string GrainFollowsCameraKeyword = "DITHERING_GRAIN_FOLLOWS_CAMERA";
    private const string GrainFlowKeyword = "DITHERING_GRAIN_FLOW";

    private const int GrayGrainPass = 0;
    private const int ColoredSoftGrainPass = 1;
    private const int ColoredCrispGrainPass = 2;

    /// <summary>The shader reads the jump counts as floats, which hold whole numbers exactly below 2^24.</summary>
    private const uint JumpCountMask = 0xFFFFFFu;

    private Shader ditheringShader = null;
    private Material ditheringMaterial = null;
    private Shader noiseLutShader = null;
    private Material noiseLutMaterial = null;
    
    public FilterMode filterMode { get; set; }

    private DitheringFeature.Settings settings;

    private RenderTargetIdentifier source { get; set; }
    private RenderTargetIdentifier destination { get; set; }

    RenderTargetHandle temporaryColorTexture;
    RenderTargetHandle destinationTexture;
    string profilerTag;

    // The grain textures' content never changes, so the pass builds each one the first time a camera needs it and keeps it.
    // A texture only grows: a camera with a smaller target reuses a larger texture.

    /// <summary>Gray grain: soft grain in red, crisp grain in green.</summary>
    private RenderTexture grayGrainTexture;

    /// <summary>Colored soft grain, with independent grain in each channel.</summary>
    private RenderTexture coloredSoftGrainTexture;

    /// <summary>Colored crisp grain, with independent grain in each channel.</summary>
    private RenderTexture coloredCrispGrainTexture;

#if !UNITY_2020_2_OR_NEWER // v8
	private ScriptableRenderer renderer;
#endif

    public DitheringPass(RenderPassEvent renderPassEvent, DitheringFeature.Settings settings, string tag)
    {
        this.renderPassEvent = renderPassEvent;
        this.settings = settings;
        profilerTag = tag;
        temporaryColorTexture.Init("_TemporaryColorTexture");

        ditheringShader = Shader.Find("Hidden/Dithering/Dithering Image Effect");
        noiseLutShader = Shader.Find("Hidden/Post FX/Grain Generator");
        CreateMissingMaterials();

        if (settings.dstType == DitheringFeature.Target.TextureID)
        {
            destinationTexture.Init(settings.dstTextureId);
        }
    }

    /// <summary>Prepares the pass for one camera.</summary>
    /// <param name="needsDepth">Whether the camera's grain follows the camera, which reads the depth texture.</param>
    public void Setup(ScriptableRenderer renderer, bool needsDepth)
    {
#if UNITY_2020_2_OR_NEWER // v10+
        ScriptableRenderPassInput input = ScriptableRenderPassInput.None;

        if (settings.requireDepthNormals)
            input |= ScriptableRenderPassInput.Normal;

        if (needsDepth)
            input |= ScriptableRenderPassInput.Depth;

        ConfigureInput(input);
#else // v8
		this.renderer = renderer;
#endif
    }

    public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
    {
        if (settings == null)
        {
            Debug.LogWarning("Bad settings for Dithering Pass!");
            return;
        }

        Dithering ditheringSettings = renderingData.cameraData.camera.GetComponent<Dithering>();

        if (ditheringSettings == null || !ditheringSettings.enabled)
            return;

        Pattern pattern = ditheringSettings.pattern;
        Palette palette = ditheringSettings.palette;

        if (palette == null)
            return;

        // A renderer data asset shared by two renderers can dispose this pass while the other renderer still runs it.
        CreateMissingMaterials();

        CommandBuffer cmd = CommandBufferPool.Get(profilerTag);
        RenderTextureDescriptor opaqueDesc = renderingData.cameraData.cameraTargetDescriptor;
        opaqueDesc.depthBufferBits = 0;

        // Set Source / Destination
#if UNITY_2020_2_OR_NEWER // v10+
        var renderer = renderingData.cameraData.renderer;
#else // v8
		// For older versions, cameraData.renderer is internal so can't be accessed. Will pass it through from AddRenderPasses instead
		var renderer = this.renderer;
#endif

        // note : Seems this has to be done in here rather than in AddRenderPasses to work correctly in 2021.2+
        if (settings.srcType == DitheringFeature.Target.CameraColor)
        {
            source = renderer.cameraColorTarget;
        }
        else if (settings.srcType == DitheringFeature.Target.TextureID)
        {
            source = new RenderTargetIdentifier(settings.srcTextureId);
        }
        else if (settings.srcType == DitheringFeature.Target.RenderTextureObject)
        {
            source = new RenderTargetIdentifier(settings.srcTextureObject);
        }

        if (settings.dstType == DitheringFeature.Target.CameraColor)
        {
            destination = renderer.cameraColorTarget;
        }
        else if (settings.dstType == DitheringFeature.Target.TextureID)
        {
            destination = new RenderTargetIdentifier(settings.dstTextureId);
        }
        else if (settings.dstType == DitheringFeature.Target.RenderTextureObject)
        {
            destination = new RenderTargetIdentifier(settings.dstTextureObject);
        }

        if (settings.setInverseViewMatrix)
        {
            Shader.SetGlobalMatrix(_InverseView, renderingData.cameraData.camera.cameraToWorldMatrix);
        }

        if (settings.dstType == DitheringFeature.Target.TextureID)
        {
            if (settings.overrideGraphicsFormat)
            {
                opaqueDesc.graphicsFormat = settings.graphicsFormat;
            }

            cmd.GetTemporaryRT(destinationTexture.id, opaqueDesc, filterMode);
        }
        
        // Global values and keywords travel inside this camera's command buffer. Two dithering cameras can render
        // in the same frame (shot transitions) and share this pass's one material.
        int grainTextureSide = SetUpGrainTextures(cmd, ditheringSettings, opaqueDesc);

        float showGrainOnly = 0f;

        if (ditheringSettings.showGrainOnly)
            showGrainOnly = 1f;

        cmd.SetGlobalFloat(_GrainSharpness, ditheringSettings.grainSharpness);
        cmd.SetGlobalFloat(_GrainShowOnly, showGrainOnly);

        Vector2 jitterOffset = Vector2.zero;

        if (ditheringSettings.grainMotion == GrainMotion.Jitter)
            jitterOffset = new Vector2(Random.Range(0, 1f), Random.Range(0, 1f)) * grainTextureSide;

        if (ditheringSettings.grainMotion == GrainMotion.Flow)
        {
            GrainFlowClock clock = ditheringSettings.grainFlowClock;
            clock.Advance(GetFlowTime(), ditheringSettings.flowLifeSeconds, ditheringSettings.flowEvolveSpeed);

            cmd.EnableShaderKeyword(GrainFlowKeyword);
            cmd.SetGlobalFloat(_GrainFlowPhase, clock.phase);
            cmd.SetGlobalFloat(_GrainFlowJumpCountA, clock.jumpCountA & JumpCountMask);
            cmd.SetGlobalFloat(_GrainFlowJumpCountB, clock.jumpCountB & JumpCountMask);
            cmd.SetGlobalFloat(_GrainFlowNoiseTime, clock.noiseTime);
            cmd.SetGlobalFloat(_GrainFlowScale, ditheringSettings.flowScale);
            cmd.SetGlobalFloat(_GrainFlowSpeed, ditheringSettings.flowSpeed);
            cmd.SetGlobalFloat(_GrainFlowLifeSeconds, ditheringSettings.flowLifeSeconds);
            cmd.SetGlobalFloat(_GrainFlowSteps, Mathf.Clamp(ditheringSettings.flowSteps, 1, Dithering.GrainFlowMaxSteps));
        }
        else
        {
            cmd.DisableShaderKeyword(GrainFlowKeyword);
        }

        // Dithering Phase
        Material material = ditheringMaterial;

        if (ditheringSettings.patternTexture == null)
            ditheringSettings.patternTexture = Texture2D.whiteTexture;
        
        Texture2D patTex = (pattern == null ? (Texture2D)ditheringSettings.patternTexture : pattern.Texture);

        material.SetFloat(_PaletteColorCount, palette.MixedColorCount);
        material.SetFloat(_PaletteHeight, palette.Texture.height);
        material.SetTexture(_PaletteTex, palette.Texture);

        material.SetFloat(_PatternSize, patTex.width);
        material.SetTexture(_PatternTex, patTex);
        material.SetVector(_Grain_Params1, new Vector2(ditheringSettings.grainLuminanceContribution, ditheringSettings.grainIntensity * 20f));
        material.SetVector(_Grain_Params2, new Vector4(1f / ditheringSettings.grainSize, 0f, jitterOffset.x, jitterOffset.y));

        cmd.SetGlobalVector(_GrainScreenSize, new Vector4(opaqueDesc.width, opaqueDesc.height, 0, 0));

        if (ditheringSettings.grainFollowsCamera)
        {
            Camera camera = renderingData.cameraData.camera;
            Transform cameraTransform = camera.transform;
            GrainOffsetTracker grainOffset = ditheringSettings.grainOffset;

            grainOffset.Advance(cameraTransform.position, cameraTransform.rotation, camera.fieldOfView, opaqueDesc.height);

            cmd.EnableShaderKeyword(GrainFollowsCameraKeyword);
            cmd.SetGlobalVector(_GrainRotationOffset, grainOffset.rotationOffset);
            cmd.SetGlobalVector(_GrainPositionOffsetAtOneMeter, grainOffset.positionOffsetAtOneMeter);
        }
        else
        {
            cmd.DisableShaderKeyword(GrainFollowsCameraKeyword);
        }

        // Write over temporary color texture with noise material
        cmd.GetTemporaryRT(temporaryColorTexture.id, opaqueDesc, filterMode);
        
        // Write over final destination with dithering material
        Blit(cmd, source, temporaryColorTexture.Identifier());
        Blit(cmd, temporaryColorTexture.Identifier(), destination, material);

        context.ExecuteCommandBuffer(cmd);
        CommandBufferPool.Release(cmd);
    }

    public override void FrameCleanup(CommandBuffer cmd)
    {
        if (settings.dstType == DitheringFeature.Target.TextureID)
        {
            cmd.ReleaseTemporaryRT(destinationTexture.id);
        }

        cmd.ReleaseTemporaryRT(temporaryColorTexture.id);
    }

    /// <summary>Destroys the pass's materials and releases the grain textures. The pass creates new ones if it renders again.</summary>
    public void Dispose()
    {
        CoreUtils.Destroy(ditheringMaterial);
        CoreUtils.Destroy(noiseLutMaterial);
        ditheringMaterial = null;
        noiseLutMaterial = null;

        ReleaseGrainTexture(ref grayGrainTexture);
        ReleaseGrainTexture(ref coloredSoftGrainTexture);
        ReleaseGrainTexture(ref coloredCrispGrainTexture);
    }

    /// <summary>Creates whichever of the dithering and grain generator materials doesn't exist yet.</summary>
    private void CreateMissingMaterials()
    {
        if (ditheringMaterial == null)
        {
            ditheringMaterial = new Material(ditheringShader);
            ditheringMaterial.hideFlags = HideFlags.HideAndDontSave;
        }

        if (noiseLutMaterial == null)
        {
            noiseLutMaterial = new Material(noiseLutShader);
            noiseLutMaterial.hideFlags = HideFlags.HideAndDontSave;
        }
    }

    /// <summary>
    /// Makes sure the grain textures this camera reads cover its target, then binds them and their side for the
    /// dithering shader in the camera's command buffer.
    /// </summary>
    /// <returns>The side, in texels, of the bound grain textures.</returns>
    private int SetUpGrainTextures(CommandBuffer cmd, Dithering ditheringSettings, RenderTextureDescriptor targetDescriptor)
    {
        int side = GrainTextureSize.GetSide(targetDescriptor.width, targetDescriptor.height, ditheringSettings.grainSize);
        RenderTexture softGrain;
        RenderTexture crispGrain;
        float colored;

        if (ditheringSettings.grainColored)
        {
            UpdateGrainTexture(cmd, ref coloredSoftGrainTexture, side, RenderTextureFormat.ARGBHalf, ColoredSoftGrainPass, "_GrainTex (colored soft)");
            UpdateGrainTexture(cmd, ref coloredCrispGrainTexture, side, RenderTextureFormat.ARGBHalf, ColoredCrispGrainPass, "_GrainTex (colored crisp)");
            softGrain = coloredSoftGrainTexture;
            crispGrain = coloredCrispGrainTexture;
            colored = 1f;
        }
        else
        {
            // The gray texture holds both grains, so it fills the crisp slot too.
            UpdateGrainTexture(cmd, ref grayGrainTexture, side, RenderTextureFormat.RGHalf, GrayGrainPass, "_GrainTex (gray)");
            softGrain = grayGrainTexture;
            crispGrain = grayGrainTexture;
            colored = 0f;
        }

        cmd.SetGlobalTexture(_GrainTex, softGrain);
        cmd.SetGlobalTexture(_GrainCrispTex, crispGrain);
        cmd.SetGlobalFloat(_GrainTextureSize, softGrain.width);
        cmd.SetGlobalFloat(_GrainColored, colored);
        return softGrain.width;
    }

    /// <summary>
    /// Makes sure a grain texture exists with at least this side, and records the draw that fills it when it is new,
    /// grew, or lost its content.
    /// </summary>
    private void UpdateGrainTexture(CommandBuffer cmd, ref RenderTexture texture, int side, RenderTextureFormat format, int generatorPass, string name)
    {
        // A lost graphics device discards the texture's content, which IsCreated reports.
        bool isCurrent = texture != null && texture.IsCreated() && texture.width >= side;

        if (isCurrent)
            return;

        bool isTooSmall = texture != null && texture.width < side;

        if (isTooSmall)
            ReleaseGrainTexture(ref texture);

        if (texture == null)
        {
            texture = new RenderTexture(side, side, 0, format);
            texture.name = name;
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Repeat;
        }

        if (!texture.IsCreated())
            texture.Create();

        // The generator wraps its noise at the texture's side, so the grain tiles without seams.
        cmd.SetGlobalFloat(_GrainTextureSize, texture.width);
        Blit(cmd, new RenderTargetIdentifier(BuiltinRenderTextureType.None), texture, noiseLutMaterial, generatorPass);
    }

    private static void ReleaseGrainTexture(ref RenderTexture texture)
    {
        if (texture == null)
            return;

        texture.Release();
        CoreUtils.Destroy(texture);
        texture = null;
    }

#if UNITY_EDITOR
    /// <summary>Editor time at the first edit-mode flow frame. Flow time counts from it, so a long editor session keeps float precision.</summary>
    private static double editorFlowTimeOrigin = -1d;
#endif

    /// <summary>Seconds on the clock that drives the grain flow. Edit mode uses the editor's clock, so the Game view previews the flow.</summary>
    private static float GetFlowTime()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            double editorTime = UnityEditor.EditorApplication.timeSinceStartup;

            if (editorFlowTimeOrigin < 0d)
                editorFlowTimeOrigin = editorTime;

            return (float)(editorTime - editorFlowTimeOrigin);
        }
#endif

        return Time.unscaledTime;
    }
}