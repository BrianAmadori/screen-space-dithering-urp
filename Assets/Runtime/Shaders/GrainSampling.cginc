#ifndef __GRAIN_SAMPLING__
#define __GRAIN_SAMPLING__

// Reads the grain texture for the dithering pass: one grain texel per screen pixel, either still or carried along
// a swirling curl-noise current. Needs shader target 3.5 for the integer hash.

#include "GrainUtils.cginc"

// Most midpoint steps one trace takes. Must match Dithering.GrainFlowMaxSteps.
#define GRAIN_FLOW_MAX_STEPS 12

// The noise lattice repeats in time with this period, which matches the flow clock's wrap. A power of two.
#define NOISE_TIME_PERIOD 4096

// Moves lattice and pixel coordinates into positive range before they become unsigned hash inputs.
#define LATTICE_SHIFT (1 << 20)

// Maps the noise gradient to pixels per second. At flowSpeed 34, currents average about 10.7 px/s,
// 95% stay under 20 px/s, and the fastest reach about 40 px/s.
#define FLOW_SPEED_SCALE 0.5

Texture2D _GrainTex;        // Gray grain: soft grain in red, crisp grain in green. Colored grain: soft grain.
Texture2D _GrainCrispTex;   // Colored grain: crisp grain. Gray grain: the gray texture again.
float _GrainColored;        // 1 when the grain textures hold colored grain.
float _GrainSharpness;      // Blend from the soft grain (0) to the crisp grain (1).

float _GrainFlowPhase;          // How far copy A is through its life, from 0 to 1. Copy B is half a life ahead.
float _GrainFlowJumpCountA;     // How many times copy A has jumped to fresh grain, a whole number below 2^24.
float _GrainFlowJumpCountB;     // How many times copy B has jumped to fresh grain, a whole number below 2^24.
float _GrainFlowNoiseTime;      // Time coordinate of the noise field.
float _GrainFlowScale;          // Width of the current's swirls, in pixels.
float _GrainFlowSpeed;          // Strength of the currents.
float _GrainFlowLifeSeconds;    // Seconds a copy travels before it jumps to fresh grain.
float _GrainFlowSteps;          // Midpoint steps per trace, from 1 to GRAIN_FLOW_MAX_STEPS.

// The one grain texel under this point, in grain texels, at this camera's sharpness. No filtering, so the value is
// exactly one texel's value. Points outside the texture wrap around it.
float3 SampleGrainTexel(float2 grainPoint)
{
    int sizeMask = int(_GrainTextureSize) - 1;
    int3 texel = int3(int2(floor(grainPoint)) & sizeMask, 0);
    float4 soft = _GrainTex.Load(texel);
    float3 grain = lerp(soft.r, soft.g, _GrainSharpness).xxx;

    if (_GrainColored > 0.5)
        grain = lerp(soft.rgb, _GrainCrispTex.Load(texel).rgb, _GrainSharpness);

    return grain;
}

// Lattice gradient in [-1, 1]^3 for one lattice point. Periodic in z with NOISE_TIME_PERIOD.
float3 LatticeGradient(int3 c)
{
    // For a power-of-two period the mask equals the positive modulo, negative z included.
    c.z &= NOISE_TIME_PERIOD - 1;
    uint3 u = uint3(c + int3(LATTICE_SHIFT, LATTICE_SHIFT, 0));
    uint h = Hash(u.x ^ Hash(u.y ^ Hash(u.z + 0x9e3779b9u)));
    uint h2 = Hash(h);
    uint h3 = Hash(h2);
    return float3(h >> 8, h2 >> 8, h3 >> 8) * (2.0 / 16777216.0) - 1.0;
}

// 3D gradient noise with quintic fade and analytic derivatives (Inigo Quilez's form): (value, d/dx, d/dy, d/dz).
float4 GradientNoiseWithDerivatives(float3 p)
{
    float3 cellFloor = floor(p);
    int3 i = int3(cellFloor);
    float3 f = p - cellFloor;
    float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float3 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);

    float3 ga = LatticeGradient(i + int3(0, 0, 0));
    float3 gb = LatticeGradient(i + int3(1, 0, 0));
    float3 gc = LatticeGradient(i + int3(0, 1, 0));
    float3 gd = LatticeGradient(i + int3(1, 1, 0));
    float3 ge = LatticeGradient(i + int3(0, 0, 1));
    float3 gf = LatticeGradient(i + int3(1, 0, 1));
    float3 gg = LatticeGradient(i + int3(0, 1, 1));
    float3 gh = LatticeGradient(i + int3(1, 1, 1));

    float va = dot(ga, f - float3(0, 0, 0));
    float vb = dot(gb, f - float3(1, 0, 0));
    float vc = dot(gc, f - float3(0, 1, 0));
    float vd = dot(gd, f - float3(1, 1, 0));
    float ve = dot(ge, f - float3(0, 0, 1));
    float vf = dot(gf, f - float3(1, 0, 1));
    float vg = dot(gg, f - float3(0, 1, 1));
    float vh = dot(gh, f - float3(1, 1, 1));

    float value = va + u.x * (vb - va) + u.y * (vc - va) + u.z * (ve - va)
        + u.x * u.y * (va - vb - vc + vd) + u.y * u.z * (va - vc - ve + vg)
        + u.z * u.x * (va - vb - ve + vf) + u.x * u.y * u.z * (-va + vb + vc - vd + ve - vf - vg + vh);

    float3 derivatives = ga + u.x * (gb - ga) + u.y * (gc - ga) + u.z * (ge - ga)
        + u.x * u.y * (ga - gb - gc + gd) + u.y * u.z * (ga - gc - ge + gg)
        + u.z * u.x * (ga - gb - ge + gf) + u.x * u.y * u.z * (-ga + gb + gc - gd + ge - gf - gg + gh)
        + du * (float3(vb - va, vc - va, ve - va)
            + u.yzx * float3(va - vb - vc + vd, va - vc - ve + vg, va - vb - ve + vf)
            + u.zxy * float3(va - vb - ve + vf, va - vb - vc + vd, va - vc - ve + vg)
            + u.yzx * u.zxy * (-va + vb + vc - vd + ve - vf - vg + vh));

    return float4(value, derivatives);
}

// The swirl of the noise field psi, in pixels per second: velocity = (dpsi/dy, -dpsi/dx). Its divergence is zero, so the
// current carries the grain without gathering it into clumps or opening gaps. The derivatives stay in noise space,
// so the swirl width changes the swirls' size and not their speed.
float2 FlowVelocity(float2 grainPixel)
{
    float3 p = float3(grainPixel / _GrainFlowScale, _GrainFlowNoiseTime);
    float4 noise = GradientNoiseWithDerivatives(p);
    return float2(noise.z, -noise.y) * FLOW_SPEED_SCALE * _GrainFlowSpeed;
}

// Where the grain now at this pixel was when its copy started: walks back along the current in _GrainFlowSteps
// midpoint steps, so the path curves. The current holds still during one trace.
float2 TraceBack(float2 grainPixel, float seconds)
{
    float stepSeconds = seconds / _GrainFlowSteps;
    float2 p = grainPixel;

    [loop]
    for (int i = 0; i < GRAIN_FLOW_MAX_STEPS; i++)
    {
        if (i >= (int)_GrainFlowSteps)
            break;

        float2 midpoint = p - FlowVelocity(p) * stepSeconds * 0.5;
        p -= FlowVelocity(midpoint) * stepSeconds;
    }

    return p;
}

// A fresh grain region for one jump, anywhere on the grain texture, in grain texels.
float2 JumpOffset(uint n)
{
    uint a = Hash(n);
    uint b = Hash(n ^ 0x68e31da4u);
    return float2(a >> 8, b >> 8) * (1.0 / 16777216.0) * _GrainTextureSize;
}

// The grain at this grain pixel, carried along the current. Two copies of the grain take turns: each pixel shows
// one texel of one copy, never a blend, so the grain stays pixel perfect. Each copy jumps to fresh grain while no
// pixel shows it, so the bending never runs away and the grain never replays.
// grainPixel: the center of the grain pixel, in screen pixels.
// texelsPerPixel: grain texels per screen pixel, 1 / grainSize.
float3 SampleFlowingGrain(float2 grainPixel, float texelsPerPixel)
{
    float phaseA = _GrainFlowPhase;
    float phaseB = frac(phaseA + 0.5);

    float2 jumpA = JumpOffset((uint)_GrainFlowJumpCountA * 2u);
    float2 jumpB = JumpOffset((uint)_GrainFlowJumpCountB * 2u + 1u);

    // Copy A's share of the pixels: 0 when it jumps, 1 at the middle of its life.
    float shareA = 1.0 - abs(2.0 * phaseA - 1.0);

    // Each pixel compares the share with its own fixed threshold, so it shows copy A or copy B, never a mix.
    // The threshold rides with the image, so pans don't make pixels switch.
    uint2 cell = uint2(int2(floor(grainPixel)) + LATTICE_SHIFT);
    bool showsA = (Hash(cell.x ^ Hash(cell.y ^ 0x5bd1e995u)) >> 8) * (1.0 / 16777216.0) < shareA;

    // Pick the copy's age and jump first, then trace once. Neighboring pixels pick different copies, so
    // branching on the trace itself would make the GPU run both traces.
    float age = phaseB * _GrainFlowLifeSeconds;
    float2 jump = jumpB;

    if (showsA)
    {
        age = phaseA * _GrainFlowLifeSeconds;
        jump = jumpA;
    }

    return SampleGrainTexel(TraceBack(grainPixel, age) * texelsPerPixel + jump);
}

#endif
