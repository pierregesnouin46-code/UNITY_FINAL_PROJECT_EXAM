// SKILL 39 - Custom skybox shader (hand-written URP HLSL) for the sky level.
// Everything is computed from the view direction, no texture:
//  - twilight gradient (horizon -> zenith) + warm sunset glow on one side of the horizon
//  - procedural twinkling stars (hash of a 3D grid cell)
//  - aurora curtains: 3 wavy ribbons with vertical streaks that drift with _Time
//  - a big moon with a soft halo
Shader "FinalProject/TwilightSky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.04, 0.03, 0.16, 1)
        _HorizonColor ("Horizon", Color) = (0.42, 0.2, 0.5, 1)
        _GroundColor ("Below horizon", Color) = (0.1, 0.06, 0.2, 1)
        [HDR] _SunsetColor ("Sunset glow", Color) = (1.4, 0.6, 0.45, 1)
        _SunsetDir ("Sunset direction", Vector) = (-1, 0, 0.4, 0)
        _StarDensity ("Star density", Float) = 220
        _StarBrightness ("Star brightness", Float) = 2.2
        [HDR] _AuroraColorA ("Aurora A", Color) = (0.2, 1.6, 0.9, 1)
        [HDR] _AuroraColorB ("Aurora B", Color) = (0.9, 0.35, 1.8, 1)
        _AuroraStrength ("Aurora strength", Float) = 0.7
        _MoonDir ("Moon direction", Vector) = (0.35, 0.45, 0.82, 0)
        [HDR] _MoonColor ("Moon", Color) = (1.6, 1.5, 1.9, 1)
        _MoonSize ("Moon size", Range(0.01, 0.2)) = 0.075
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor, _HorizonColor, _GroundColor, _SunsetColor;
                float4 _SunsetDir, _MoonDir;
                float _StarDensity, _StarBrightness;
                half4 _AuroraColorA, _AuroraColorB, _MoonColor;
                float _AuroraStrength, _MoonSize;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert (Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.dir = input.positionOS.xyz;
                return o;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;

                // 1. Gradient
                float3 col = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(saturate(h), 0.55));
                col = h < 0 ? lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-h * 4.0)) : col;

                // 2. Sunset glow hugging one side of the horizon
                float3 flat = normalize(float3(d.x, 0.0001, d.z));
                float sunset = pow(saturate(dot(flat, normalize(_SunsetDir.xyz))), 5.0);
                col += _SunsetColor.rgb * sunset * exp(-abs(h) * 7.0);

                // 3. Stars (one random star per grid cell, only some cells lit)
                float3 p = d * _StarDensity;
                float3 cell = floor(p);
                float rnd = Hash(cell);
                float3 starPos = float3(Hash(cell + 1.3), Hash(cell + 7.1), Hash(cell + 3.7)) * 0.6 + 0.2;
                float dist = length(frac(p) - starPos);
                float star = step(0.975, rnd) * smoothstep(0.12, 0.0, dist);
                float twinkle = 0.55 + 0.45 * sin(_Time.y * (2.0 + rnd * 4.0) + rnd * 60.0);
                col += star * twinkle * _StarBrightness * saturate(h * 5.0);

                // 4. Aurora: three wavy ribbons with vertical streaks
                float azimuth = atan2(d.z, d.x);
                float3 aurora = 0;
                [unroll] for (int k = 0; k < 3; k++)
                {
                    // lower edge of the curtain waves slowly around the sky
                    float bottom = 0.22 + 0.09 * k + 0.05 * sin(azimuth * 2.0 + _Time.y * 0.07 + k * 2.1)
                                 + 0.02 * sin(azimuth * 7.0 - _Time.y * 0.11);
                    float above = h - bottom;
                    // sharp bottom, long soft fade upward = curtain of light
                    float curtain = smoothstep(-0.01, 0.015, above) * exp(-max(above, 0.0) / (0.10 + 0.03 * k));
                    // thin vertical rays that shimmer
                    float rays = pow(0.5 + 0.5 * sin(azimuth * (90.0 + 23.0 * k) + sin(azimuth * 9.0 + _Time.y * 0.3) * 4.0), 4.0);
                    rays = 0.25 + 0.75 * rays;
                    float side = smoothstep(0.1, 0.7, 0.5 + 0.5 * sin(azimuth + k * 1.7)); // not all around the sky
                    float3 tint = lerp(_AuroraColorA.rgb, _AuroraColorB.rgb, saturate(above * 6.0 + k * 0.3));
                    aurora += tint * curtain * rays * side * 0.8;
                }
                col += aurora * _AuroraStrength * saturate(h * 6.0);

                // 5. Moon disc + halo
                float m = dot(d, normalize(_MoonDir.xyz));
                float moonEdge = cos(_MoonSize);
                float disc = smoothstep(moonEdge, moonEdge + 0.0008, m);
                float craters = 0.82 + 0.18 * Hash(floor(d * 90.0));
                col = lerp(col, _MoonColor.rgb * craters, disc);
                col += _MoonColor.rgb * 0.25 * pow(saturate(m), 180.0);
                col += _MoonColor.rgb * 0.06 * pow(saturate(m), 12.0);

                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
