Shader "Hidden/Post FX/Grain Generator"
{
    CGINCLUDE
        
        #pragma exclude_renderers d3d11_9x
        #pragma target 3.5
        #include "UnityCG.cginc"
        #include "GrainUtils.cginc"
        #include "Common_Grain.cginc"

        // Scales the crisp grain to the soft grain's strength: std(Step2) / std(Step1) for uniform noise,
        // derived from the two kernels (0.02727 / 0.15404).
        #define CRISP_GRAIN_SCALE 0.17705

        // Gray grain: soft grain in red, crisp grain in green.
        float2 FragGrain(VaryingsDefault i) : SV_Target
        {
            float2 texel = i.uv * _GrainTextureSize;
            return float2(Step2(texel, 0u), Step1(texel, 0u) * CRISP_GRAIN_SCALE);
        }

        float4 FragGrainColored(VaryingsDefault i) : SV_Target
        {
            float3 grain = Step3(i.uv * _GrainTextureSize);
            return float4(grain, 1.0);
        }

        float4 FragGrainColoredCrisp(VaryingsDefault i) : SV_Target
        {
            float3 grain = Step3Crisp(i.uv * _GrainTextureSize) * CRISP_GRAIN_SCALE;
            return float4(grain, 1.0);
        }

    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            CGPROGRAM

                #pragma vertex VertDefault
                #pragma fragment FragGrain

            ENDCG
        }

        Pass
        {
            CGPROGRAM

                #pragma vertex VertDefault
                #pragma fragment FragGrainColored

            ENDCG
        }

        Pass
        {
            CGPROGRAM

                #pragma vertex VertDefault
                #pragma fragment FragGrainColoredCrisp

            ENDCG
        }
    }
}
