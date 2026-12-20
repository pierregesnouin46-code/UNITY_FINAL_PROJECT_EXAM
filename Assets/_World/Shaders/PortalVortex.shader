// SKILL 39 - Custom shader: the swirling surface of the magic portal (hand-written URP HLSL).
//  - polar coordinates (angle, radius) around the centre of the quad
//  - spiral arms: sin(angle * arms + radius * twist - time) -> rotating vortex
//  - a few layers at different speeds give depth; bright rim at the edge, glowing core
//  - _Open (0..1) is driven by Portal.cs: it grows the visible disc from the centre
// Additive blending, both sides visible.
Shader "FinalProject/PortalVortex"
{
    Properties
    {
        [HDR] _ColorA ("Outer colour", Color) = (0.6, 0.25, 2.5, 1)
        [HDR] _ColorB ("Inner colour", Color) = (0.2, 2.2, 2.0, 1)
        _Arms ("Spiral arms", Float) = 4
        _Twist ("Twist", Float) = 7
        _Speed ("Speed", Float) = 2.2
        _Open ("Open", Range(0, 1)) = 1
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
                half4 _ColorA, _ColorB;
                float _Arms, _Twist, _Speed, _Open;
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

            half4 frag (Varyings i) : SV_Target
            {
                float2 c = i.uv * 2.0 - 1.0;
                float r = length(c);
                float a = atan2(c.y, c.x);
                float t = _Time.y * _Speed;

                float s1 = sin(a * _Arms + r * _Twist - t) * 0.5 + 0.5;
                float s2 = sin(a * (_Arms + 2.0) - r * (_Twist * 1.6) + t * 1.7) * 0.5 + 0.5;
                float swirl = s1 * 0.65 + s2 * 0.35;
                swirl = smoothstep(0.25, 1.0, swirl);

                float radius = max(_Open, 0.001);
                float edge = smoothstep(radius, radius - 0.12, r);           // soft outer edge
                float rim = exp(-pow((r - radius * 0.93) / 0.05, 2.0));      // bright ring
                float core = pow(saturate(1.0 - r / radius), 2.5);           // glowing centre

                float3 col = lerp(_ColorA.rgb, _ColorB.rgb, saturate(core * 1.5 + swirl * 0.3));
                col *= 0.35 + swirl * 1.2 + core * 1.5;
                col += _ColorB.rgb * rim * 1.2;

                float alpha = saturate(edge * (0.55 + swirl * 0.45) + rim) * _Open;
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
