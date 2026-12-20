// SKILL 39 - Custom shader for flowing magical energy (hand-written URP HLSL), additive.
// Used by: the glowing waterfalls, the ley lines between the islands (LineRenderer),
// the moonwell light column and the final beam of light.
//  - two layers of streaks scroll along the flow axis at different speeds
//  - soft fade across the width (and optionally at both ends)
//  - multiplied by the vertex colour, so LineRenderer colours can dim/brighten it at runtime
Shader "FinalProject/EnergyFlow"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (0.3, 1.5, 2.0, 1)
        _Speed ("Flow speed", Float) = 1.5
        _Tiling ("Tiling along the flow", Float) = 3
        _Streaks ("Streaks across", Float) = 9
        _WidthFade ("Fade across the width (0 = none)", Range(0, 1)) = 1
        _EndFade ("Fade at both ends", Range(0, 0.5)) = 0.1
        [Toggle] _FlowAlongU ("Flow along U (LineRenderer)", Float) = 0
        _Base ("Base glow", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Speed, _Tiling, _Streaks, _WidthFade, _EndFade, _FlowAlongU, _Base;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            Varyings vert (Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = _FlowAlongU > 0.5 ? input.uv.yx : input.uv; // x = across, y = along the flow
                o.color = input.color;
                return o;
            }

            float Hash(float n) { return frac(sin(n) * 43758.5453); }

            half4 frag (Varyings i) : SV_Target
            {
                float across = i.uv.x;
                float along = i.uv.y;
                float t = _Time.y * _Speed;

                // Each column gets a random phase so the streaks do not line up
                float column = floor(across * _Streaks);
                float phase = Hash(column + 1.7) * 6.28;
                float s1 = sin((along * _Tiling + t) * 6.28 + phase) * 0.5 + 0.5;
                float s2 = sin((along * _Tiling * 2.3 + t * 1.7) * 6.28 + phase * 2.0) * 0.5 + 0.5;
                float streak = pow(s1, 3.0) * 0.7 + pow(s2, 4.0) * 0.5;

                float width = lerp(1.0, sin(across * 3.14159), _WidthFade);
                float ends = smoothstep(0.0, _EndFade + 1e-4, along) * smoothstep(1.0, 1.0 - _EndFade - 1e-4, along);

                float intensity = (_Base + streak) * width * ends;
                half3 col = _Color.rgb * i.color.rgb * intensity;
                return half4(col, saturate(intensity) * i.color.a);
            }
            ENDHLSL
        }
    }
}
