// SKILL 39 - Anime sword slash (additive, procedural, no texture).
// Drawn on an arc-shaped ribbon mesh: uv.x goes along the arc (0 -> 1, direction of the swing),
// uv.y goes across it (0 inner edge -> 1 outer edge, where the blade tip passes).
//  - _Progress moves the "head" of the slash along the arc; behind it a crescent tail thins out
//  - the outer edge is a white-hot line, the body is emerald, the tail breaks up with scrolling noise
//  - faint speed lines inside the crescent
Shader "FinalProject/VFX/Slash"
{
    Properties
    {
        [HDR] _CoreColor ("Core (edge line)", Color) = (3.5, 6, 5, 1)
        [HDR] _BodyColor ("Body", Color) = (0.15, 2.6, 1.2, 1)
        _Progress ("Progress", Range(0, 1.6)) = 1
        _TailLength ("Tail Length", Range(0.05, 1)) = 0.6
        _Fade ("Fade", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Slash"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FXCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _BodyColor;
                half _Progress;
                half _TailLength;
                half _Fade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert (Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                return o;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float along = input.uv.x;
                float across = input.uv.y;
                float s = (_Progress - along) / _TailLength;      // 0 at the head, 1 at the end of the tail
                if (s < 0.0 || s > 1.0) return 0;
                float body = 1.0 - s;

                // crescent: thick near the head, thin at the end of the tail
                float thickness = lerp(0.04, 0.95, pow(body, 0.55));
                float innerEdge = 1.0 - thickness;
                half m = smoothstep(innerEdge, innerEdge + 0.06, across) * (1.0 - smoothstep(0.965, 1.0, across));
                m *= smoothstep(0.0, 0.02, s); // crisp head

                // the tail breaks into streaks
                float n = FxNoise(float2(along * 18.0 - _Time.y * 3.0, across * 4.0));
                m *= smoothstep(s * 0.95 - 0.05, s * 0.95 + 0.1, n + 0.25);

                // white-hot outer line + speed lines
                half core = smoothstep(0.8, 0.97, across) * pow(body, 0.7);
                half lines = smoothstep(0.85, 1.0, frac(across * 9.0 + along * 2.0)) * 0.35 * body;
                half3 c = _BodyColor.rgb * (0.55 + 0.6 * body + lines) + _CoreColor.rgb * core;
                return half4(c * m * _Fade, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
