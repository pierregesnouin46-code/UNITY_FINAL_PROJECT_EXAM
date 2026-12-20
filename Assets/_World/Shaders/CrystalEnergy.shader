// SKILL 39 - Custom shader-based visual effect (hand-written URP HLSL shader).
//
// Energy crystal:
//  - simple diffuse lighting from the main light (so the crystal still has volume)
//  - FRESNEL rim: edges facing away from the camera glow more (1 - N.V)^power
//  - ENERGY BANDS: bright stripes scrolling upward, computed from the world-space height and _Time
//  - PULSE: slow sine on the whole emission
//  - _Awake (0..1) is driven by AwakenCrystal.cs: dormant crystals barely glow, awakened ones shine
//  - _Highlight adds a soft glow when the player looks at the crystal
// Output values above 1 (HDR) so a Bloom post-process makes them glow.
Shader "FinalProject/CrystalEnergy"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.08, 0.25, 0.18, 1)
        [HDR] _EmissionColor ("Energy Color", Color) = (0.3, 4, 1.2, 1)
        _Awake ("Awake", Range(0, 1)) = 0
        _Highlight ("Highlight", Range(0, 1)) = 0
        _FresnelPower ("Fresnel Power", Range(0.5, 8)) = 2.5
        _BandScale ("Band Scale", Float) = 5
        _BandSpeed ("Band Speed", Float) = 1.5
        _PulseSpeed ("Pulse Speed", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _EmissionColor;
            half _Awake;
            half _Highlight;
            half _FresnelPower;
            half _BandScale;
            half _BandSpeed;
            half _PulseSpeed;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardCrystal"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            Varyings vert (Attributes input)
            {
                Varyings output;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));

                // Diffuse from the sun (wrapped so the dark side is not black)
                Light mainLight = GetMainLight();
                half ndl = saturate(dot(normal, mainLight.direction)) * 0.6 + 0.4;
                half3 color = _BaseColor.rgb * (ndl * mainLight.color + 0.25);

                // Fresnel rim
                half fresnel = pow(1.0 - saturate(dot(normal, viewDir)), _FresnelPower);

                // Energy bands scrolling upward
                half band = sin(input.positionWS.y * _BandScale - _Time.y * _BandSpeed) * 0.5 + 0.5;
                band = smoothstep(0.65, 1.0, band);

                // Global pulse; dormant crystals keep only 8% of the energy
                half pulse = sin(_Time.y * _PulseSpeed) * 0.5 + 0.5;
                half energy = lerp(0.08, 1.0, _Awake) * (0.65 + 0.35 * pulse);

                half3 emission = _EmissionColor.rgb * (fresnel * 1.5 + band * _Awake) * energy;
                emission += _EmissionColor.rgb * 0.25 * _Highlight;

                color += emission;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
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
            #pragma vertex shadowVert
            #pragma fragment shadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            float4 shadowVert (ShadowAttributes input) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }

            half4 shadowFrag () : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
