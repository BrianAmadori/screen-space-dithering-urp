using System;
using Brian.Dithering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;

[RequireComponent(typeof(Camera))]
public class Dithering : MonoBehaviour
{
    public bool enabled = false;

    public Palette palette = null;
    public Pattern pattern = null;
    public Texture2D patternTexture = null;

    [Header("Grain")] 
    public bool grainColored = false;

    [Range(0f, 1f), Tooltip("Grain strength. Higher means more visible grain.")]
    public float grainIntensity = 0;

    [Range(0.3f, 3f), Tooltip("Grain particle size.")]
    public float grainSize = 0;

    [Range(0f, 1f), Tooltip("Controls the noisiness response curve based on scene luminance. Lower values mean less noise in dark areas.")]
    public float grainLuminanceContribution = 0;

    [Range(0f, 1f), Tooltip("Blends the grain from soft blobs (0) to crisp grain (1), at about the same strength.")]
    public float grainSharpness = 0f;

    [Header("Grain motion")]
    [FormerlySerializedAs("grainAnimated")]
    [Tooltip("Still keeps the grain in place. Flow carries it along swirling currents. Jitter jumps it to a random offset every frame.")]
    public GrainMotion grainMotion = GrainMotion.Still;

    [Tooltip("Moves the grain with the image when the camera rotates or moves. Off keeps the grain fixed on the screen.")]
    public bool grainFollowsCamera = true;

    [Header("Grain flow")]
    [Tooltip("Width of the current's swirls, in pixels.")]
    public float flowScale = 54f;

    [Tooltip("Strength of the currents. At 34, grain moves about 10 px/s on average and up to about 40 px/s.")]
    public float flowSpeed = 34f;

    [Tooltip("How fast the currents change shape. 0 keeps them fixed.")]
    public float flowEvolveSpeed = 0.08f;

    [Tooltip("Seconds a copy of the grain travels before it jumps to fresh grain. Longer lives bend the grain further.")]
    public float flowLifeSeconds = 0.5f;

    [Range(1, GrainFlowMaxSteps), Tooltip("Steps that trace the grain along the curving current. More steps follow tighter swirls.")]
    public int flowSteps = 1;

    [Tooltip("Shows the grain alone, without the scene or the palette, to tune the flow.")]
    public bool showGrainOnly = false;

    /// <summary>Most trace steps the flow takes per pixel. Must match GRAIN_FLOW_MAX_STEPS in GrainSampling.cginc.</summary>
    public const int GrainFlowMaxSteps = 12;

    /// <summary>Totals this camera's image motion, so the grain can travel with the image.</summary>
    public readonly GrainOffsetTracker grainOffset = new GrainOffsetTracker();

    /// <summary>Advances this camera's grain flow.</summary>
    public readonly GrainFlowClock grainFlowClock = new GrainFlowClock();

    private void OnEnable()
    {
        grainOffset.Forget();
        grainFlowClock.Forget();
    }
}