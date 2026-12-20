// SKILL 39 - Energy cylinder (additive): light pillar of the ultimate, wind band of the whirlwind.
// Drawn on an open cylinder: uv.x around it, uv.y from bottom (0) to top (1).
// Scrolling, twisted noise streaks; soft bottom and top; _Fade fades it out.
Shader "FinalProject/VFX/Pillar"
{
    Properties
    {
        [HDR] _ColorA ("Main Colour", Color) = (0.2, 2.6, 1.2, 1)
        [HDR] _ColorB ("Streak Colour", Color) = (3, 6, 5, 1)
        _Speed ("Scroll Speed", Float) = 3
        _Twist ("Twist", Float) = 2
        _Streaks ("Streak Count", Float) = 14
        _Fade ("Fade", Range(0, 1)) = 1
        _Bottom ("Bottom Softness", Range(0.001, 1)) = 0.08
        _Top ("Top Softness", Range(0.001, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Pillar"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FXCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ColorA;
                half4 _ColorB;
                half _Speed;
                half _Twist;
                half _Streaks;
                half _Fade;
                half _Bottom;
                half _Top;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float edge : TEXCOORD1; };

            Varyings vert (Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.uv = input.uv;
                float3 n = TransformObjectToWorldNormal(input.normalOS);
                float3 v = normalize(GetWorldSpaceViewDir(p.positionWS));
                o.edge = 1.0 - abs(dot(n, v));            // brighter on the silhouette of the cylinder
                return o;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float n = FxNoise(float2(uv.x * _Streaks + uv.y * _Twist, uv.y * 2.5 - _Time.y * _Speed));
                half streak = smoothstep(0.55, 0.85, n);
                half vertical = smoothstep(0.0, _Bottom, uv.y) * (1.0 - smoothstep(1.0 - _Top, 1.0, uv.y));
                half3 c = _ColorA.rgb * (0.25 + 0.6 * input.edge) + _ColorB.rgb * streak * streak;
                return half4(c * vertical * _Fade, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
