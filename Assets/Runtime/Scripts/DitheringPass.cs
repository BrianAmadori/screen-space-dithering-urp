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

    private const string GrainFollowsCameraKeyword = "DITHERING_GRAIN_FOLLOWS_CAMERA";

    /// <summary>Side length, in texels, of the square grain texture. Must match GRAIN_TEXTURE_SIZE in GrainUtils.cginc.</summary>
    private const int GrainTextureSize = 512;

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

    /// <summary>Grain texture the dithering material samples. Its content never changes, so the pass builds it once and keeps it.</summary>
    private RenderTexture grainTexture;

    /// <summary>Whether grainTexture holds colored grain rather than gray grain.</summary>
    private bool grainTextureColored;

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
        
        float rndOffsetX = 0;
        float rndOffsetY = 0;

        if(ditheringSettings.grainAnimated)
        {
            rndOffsetX = Random.Range(0, 1f);
            rndOffsetY = Random.Range(0, 1f);
        }

        // A lost graphics device discards the texture's content, which IsCreated reports.
        bool grainTextureIsCurrent = grainTexture != null && grainTexture.IsCreated() && grainTextureColored == ditheringSettings.grainColored;

        if (!grainTextureIsCurrent)
            GenerateGrainTexture(cmd, ditheringSettings.grainColored);

        cmd.SetGlobalTexture(_GrainTex, grainTexture);
        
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
        material.SetVector(_Grain_Params2, new Vector4((float)opaqueDesc.width / GrainTextureSize / ditheringSettings.grainSize, (float)opaqueDesc.height / GrainTextureSize / ditheringSettings.grainSize, rndOffsetX, rndOffsetY));

        // Global values and keywords travel inside this camera's command buffer. Two dithering cameras can render
        // in the same frame (shot transitions) and share this pass's one material.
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

    /// <summary>Destroys the pass's materials and releases the grain texture. The pass creates new ones if it renders again.</summary>
    public void Dispose()
    {
        CoreUtils.Destroy(ditheringMaterial);
        CoreUtils.Destroy(noiseLutMaterial);
        ditheringMaterial = null;
        noiseLutMaterial = null;

        if (grainTexture == null)
            return;

        grainTexture.Release();
        CoreUtils.Destroy(grainTexture);
        grainTexture = null;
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

    /// <summary>Records the draw that fills the grain texture with gray or colored grain, allocating the texture first if needed.</summary>
    private void GenerateGrainTexture(CommandBuffer cmd, bool colored)
    {
        if (grainTexture == null)
        {
            grainTexture = new RenderTexture(GrainTextureSize, GrainTextureSize, 0, RenderTextureFormat.ARGBHalf);
            grainTexture.name = "_GrainTex";
            grainTexture.hideFlags = HideFlags.HideAndDontSave;
            grainTexture.filterMode = FilterMode.Point;
            grainTexture.wrapMode = TextureWrapMode.Repeat;
        }

        if (!grainTexture.IsCreated())
            grainTexture.Create();

        int generatorPass = 0;

        if (colored)
            generatorPass = 1;

        Blit(cmd, new RenderTargetIdentifier(BuiltinRenderTextureType.None), grainTexture, noiseLutMaterial, generatorPass);
        grainTextureColored = colored;
    }
}