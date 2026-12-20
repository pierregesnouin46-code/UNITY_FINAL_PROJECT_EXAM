// SKILL 39 - Hand-written URP shader: anime-style crystal for the golem's techniques.
//
//  - TOON LIGHTING: the sun light is cut into 3 flat bands (no smooth gradient) + a hard specular dot
//  - FACETS: the meshes have one normal per triangle, so every facet gets its own flat colour
//  - COLOUR GRADIENT along the crystal: deep emerald at the base -> bright mint -> almost white tip
//  - FAKE INNER FACETS: view-dependent stripes that slide when the camera moves (looks like refraction)
//  - SHARP RIM: a crisp light outline on the silhouette (anime rim light)
//  - TWINKLES: tiny star points that flash randomly on the surface
//  - GROW (0..1): the crystal is revealed from the bottom up with a glowing cut line
//  - DISSOLVE (0..1): noise break-up with glowing edges when the crystal shatters
//  - FLASH (0..1): white hit flash when it appears
//  - OUTLINE: second pass (inverted hull) drawing a dark emerald contour, like a cel-shaded drawing
// Values above 1 (HDR) feed the Bloom post-process.
Shader "FinalProject/StylizedCrystal"
{
    Properties
    {
        _DeepColor ("Base (deep)", Color) = (0.0, 0.1, 0.09, 1)
        _MidColor ("Middle", Color) = (0.02, 0.62, 0.42, 1)
        [HDR] _TipColor ("Tip", Color) = (0.5, 1.9, 1.45, 1)
        [HDR] _RimColor ("Rim", Color) = (0.8, 2.5, 1.9, 1)
        [HDR] _EdgeColor ("Cut / Dissolve Edge", Color) = (3, 9, 6, 1)
        _Glow ("Inner Glow", Range(0, 3)) = 1
        _RimWidth ("Rim Width", Range(0, 1)) = 0.2
        _Grow ("Grow", Range(0, 1)) = 1
        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _Flash ("Flash", Range(0, 1)) = 0
        _OutlineColor ("Outline", Color) = (0.0, 0.07, 0.05, 1)
        _OutlineWidth ("Outline Width (m)", Range(0, 0.1)) = 0.022
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "FXCommon.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _DeepColor;
            half4 _MidColor;
            half4 _TipColor;
            half4 _RimColor;
            half4 _EdgeColor;
            half _Glow;
            half _RimWidth;
            half _Grow;
            half _Dissolve;
            half _Flash;
            half4 _OutlineColor;
            half _OutlineWidth;
        CBUFFER_END

        // uv0.x = random seed of the crystal, uv0.y = height inside the crystal (0 base -> 1 tip)
        // uv1.x = height inside the whole cluster (used by Grow), uv2 = smooth normal (outline)

        // Grow + dissolve clipping, returns the glow of the cut lines
        half ClipCrystal(float clusterHeight, float3 positionOS)
        {
            float cut = _Grow * 1.06 - clusterHeight;
            clip(cut);
            half growEdge = (1.0 - saturate(cut / 0.07)) * saturate((1.0 - _Grow) * 25.0);

            half dissolveEdge = 0;
            if (_Dissolve > 0.001)
            {
                float n = FxNoise(positionOS.xy * 7.0 + positionOS.z * 5.0) * 0.7 + FxNoise(positionOS.zy * 15.0) * 0.3;
                float d = n - _Dissolve * 1.05;
                clip(d);
                dissolveEdge = 1.0 - saturate(d / 0.09);
            }
            return max(growEdge, dissolveEdge);
        }
        ENDHLSL

        Pass
        {
            Name "ToonCrystal"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv0        : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 uv         : TEXCOORD2;   // xy = uv0, z = cluster height
                float3 positionOS : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
            };

            Varyings vert (Attributes input)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = float4(input.uv0, input.uv1.x, 0);
                o.positionOS = input.positionOS.xyz;
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 frag (Varyings input, bool frontFace : SV_IsFrontFace) : SV_Target
            {
                half cutGlow = ClipCrystal(input.uv.z, input.positionOS);

                float3 N = normalize(input.normalWS) * (frontFace ? 1 : -1);
                float3 V = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float h = saturate(input.uv.y);
                float seed = input.uv.x;

                // Colour gradient base -> tip
                half3 grad = lerp(_DeepColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.75, h));
                grad = lerp(grad, _TipColor.rgb, smoothstep(0.7, 1.0, h));

                // Toon light: 3 flat bands
                float ndl = dot(N, sun.direction) * 0.5 + 0.5;
                ndl *= lerp(0.55, 1.0, sun.shadowAttenuation);
                half band = 0.38 + 0.32 * smoothstep(0.42, 0.46, ndl) + 0.3 * smoothstep(0.7, 0.74, ndl);
                half3 color = grad * band * (sun.color * 0.55 + 0.45);

                // Fake refraction: stripes that move with the view direction
                float nv = saturate(dot(N, V));
                half inner = smoothstep(0.55, 0.6, frac(nv * 2.6 + seed * 7.3 + h * 1.4)) * 0.45;

                // Crisp anime rim
                half rim = smoothstep(1.0 - _RimWidth, 1.0 - _RimWidth + 0.04, 1.0 - nv);

                // Hard specular dot
                float3 H = normalize(sun.direction + V);
                half spec = smoothstep(0.955, 0.965, dot(N, H)) * sun.shadowAttenuation;

                // Random twinkles
                float2 cell = floor(input.positionWS.xz * 9.0 + input.positionWS.y * 7.0);
                half twinkle = step(0.988, FxHash21(cell + floor(_Time.y * 7.0)));

                half3 emission = grad * _Glow * (0.15 + 0.75 * h)
                               + _MidColor.rgb * inner * _Glow
                               + _RimColor.rgb * rim
                               + spec * 2.2
                               + _TipColor.rgb * twinkle * 2.0
                               + _EdgeColor.rgb * cutGlow * cutGlow * 2.5;
                color += emission;
                color = lerp(color, half3(5.0, 7.0, 6.0), _Flash);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        // Cel-shading contour: the back faces pushed outward along the smooth normal
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv1        : TEXCOORD1;
                float3 smoothN    : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float  height     : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            Varyings vert (Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 n = input.smoothN;
                if (dot(n, n) > 0.0001)
                    positionWS += normalize(TransformObjectToWorldNormal(n)) * _OutlineWidth;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.height = input.uv1.x;
                o.positionOS = input.positionOS.xyz;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag (Varyings input) : SV_Target
            {
                half cutGlow = ClipCrystal(input.height, input.positionOS);
                half3 c = _OutlineColor.rgb + _EdgeColor.rgb * cutGlow * 0.6 + half3(3, 4, 3.5) * _Flash;
                return half4(MixFog(c, input.fogFactor), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv1        : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float  height     : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
            };

            Varyings vert (Attributes input)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.height = input.uv1.x;
                o.positionOS = input.positionOS.xyz;
                return o;
            }

            half4 frag (Varyings input) : SV_Target
            {
                ClipCrystal(input.height, input.positionOS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv1        : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float  height     : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
            };

            Varyings vert (Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.height = input.uv1.x;
                o.positionOS = input.positionOS.xyz;
                return o;
            }

            half4 frag (Varyings input) : SV_Target
            {
                ClipCrystal(input.height, input.positionOS);
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
