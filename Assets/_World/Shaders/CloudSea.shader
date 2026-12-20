// SKILL 39 - Custom shader: the sea of clouds far below the floating isles (hand-written URP HLSL).
//  - fractal value noise (4 octaves) in world space, two layers drifting in different directions
//  - soft cloud edges (smoothstep on the noise) + lighter tops / darker valleys
//  - fades out with distance so the plane has no visible border
Shader "FinalProject/CloudSea"
{
    Properties
    {
        _Color ("Cloud colour", Color) = (0.62, 0.5, 0.82, 1)
        _ShadowColor ("Valley colour", Color) = (0.2, 0.13, 0.35, 1)
        _Scale ("Noise scale", Float) = 0.012
        _Speed ("Drift speed", Float) = 0.01
        _Coverage ("Coverage", Range(0, 1)) = 0.45
        _FadeStart ("Fade start (m)", Float) = 250
        _FadeEnd ("Fade end (m)", Float) = 650
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _ShadowColor;
                float _Scale, _Speed, _Coverage, _FadeStart, _FadeEnd;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings vert (Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0, a = 0.5;
                [unroll] for (int k = 0; k < 4; k++) { v += a * Noise(p); p *= 2.03; a *= 0.5; }
                return v;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float2 p = i.positionWS.xz * _Scale;
                float t = _Time.y * _Speed;
                float n = Fbm(p + float2(t, t * 0.6)) * 0.65 + Fbm(p * 1.7 - float2(t * 0.8, -t)) * 0.35;

                float density = smoothstep(1.0 - _Coverage - 0.2, 1.0 - _Coverage + 0.25, n);
                float3 col = lerp(_ShadowColor.rgb, _Color.rgb, smoothstep(0.3, 0.8, n));

                float dist = length(i.positionWS.xz);
                float fade = 1.0 - smoothstep(_FadeStart, _FadeEnd, dist);
                return half4(col, density * fade * 0.92);
            }
            ENDHLSL
        }
    }
}
