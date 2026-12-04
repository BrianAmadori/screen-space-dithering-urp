#ifndef __GRAIN_UTILS__
#define __GRAIN_UTILS__

// Implementation based on Timothy Lottes' "Large Grain"
// Reference code: https://www.shadertoy.com/view/4sSXDW
// Other article of interest: http://devlog-martinsh.blogspot.fr/2013/05/image-imperfections-and-film-grain-post.html

// Side, in texels, of the square grain texture being built or sampled: a power of two.
float _GrainTextureSize;

// Scrambles a 32-bit integer into a uniformly distributed 32-bit integer.
uint Hash(uint x)
{
    x ^= x >> 16;
    x *= 0x7feb352du;
    x ^= x >> 15;
    x *= 0x846ca68bu;
    x ^= x >> 16;
    return x;
}

// Returns white noise in [0, 1) for the texel at grain texture coordinates n, in texels.
// Coordinates outside the texture wrap around it, so the filtered texture tiles without seams.
// Each seed selects an independent noise field.
float Noise(float2 n, uint seed)
{
    // An integer hash, not the common sin hash: 32-bit sin angle reduction gives texels 2 across and 13 down
    // the same value, and the grain repeats at that step.
    uint2 texel = asuint(int2(floor(n))) & (uint(_GrainTextureSize) - 1u);
    uint hash = Hash(texel.x ^ Hash(texel.y ^ Hash(seed)));
    return (hash >> 8) * (1.0 / 16777216.0);
}

float Step1(float2 uv, uint seed)
{
    float b = 2.0, c = -12.0;
    return (1.0 / (4.0 + b * 4.0 + abs(c))) * (
        Noise(uv + float2(-1.0, -1.0), seed) +
        Noise(uv + float2( 0.0, -1.0), seed) * b +
        Noise(uv + float2( 1.0, -1.0), seed) +
        Noise(uv + float2(-1.0,  0.0), seed) * b +
        Noise(uv + float2( 0.0,  0.0), seed) * c +
        Noise(uv + float2( 1.0,  0.0), seed) * b +
        Noise(uv + float2(-1.0,  1.0), seed) +
        Noise(uv + float2( 0.0,  1.0), seed) * b +
        Noise(uv + float2( 1.0,  1.0), seed)
    );
}

float Step2(float2 uv, uint seed)
{
    float b = 2.0, c = 4.0;
    return (1.0 / (4.0 + b * 4.0 + abs(c))) * (
        Step1(uv + float2(-1.0, -1.0), seed) +
        Step1(uv + float2( 0.0, -1.0), seed) * b +
        Step1(uv + float2( 1.0, -1.0), seed) +
        Step1(uv + float2(-1.0,  0.0), seed) * b +
        Step1(uv + float2( 0.0,  0.0), seed) * c +
        Step1(uv + float2( 1.0,  0.0), seed) * b +
        Step1(uv + float2(-1.0,  1.0), seed) +
        Step1(uv + float2( 0.0,  1.0), seed) * b +
        Step1(uv + float2( 1.0,  1.0), seed)
    );
}

float3 Step3(float2 uv)
{
    // Each channel gets its own seed, so the three channels hold independent grain.
    float a = Step2(uv, 1u);
    float b = Step2(uv, 2u);
    float c = Step2(uv, 3u);
    return float3(a, b, c);
}

// The crisp grain that Step3 blurs, with the same seed per channel.
float3 Step3Crisp(float2 uv)
{
    float a = Step1(uv, 1u);
    float b = Step1(uv, 2u);
    float c = Step1(uv, 3u);
    return float3(a, b, c);
}

#endif