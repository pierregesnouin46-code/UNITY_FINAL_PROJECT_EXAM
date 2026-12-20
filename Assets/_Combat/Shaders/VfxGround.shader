// SKILL 39 - Ground effects of the golem's techniques (additive, procedural, drawn on a flat quad).
// _Mode chooses the effect:
//   0 = SHOCKWAVE  : a ring that grows with _Progress, white-hot front, emerald trail, broken by noise
//   1 = CRACKS     : glowing fissures (Voronoi cell borders) revealed from the centre (circle)
//                    or from the start of a line (_Shape = 1, the quad is stretched forward)
//   2 = RUNE CIRCLE: magic circle (rings, ticks, two triangles, glyphs) drawn as an angular sweep
//                    with _Progress and slowly turning
// _Fade fades everything out. uv (0..1) of the quad, centre = (0.5, 0.5).
Shader "FinalProject/VFX/Ground"
{
    Properties
    {
        [Enum(Shockwave,0,Cracks,1,Runes,2)] _Mode ("Mode", Float) = 0
        [Enum(Circle,0,Line,1)] _Shape ("Crack Shape", Float) = 0
        [HDR] _ColorA ("Main Colour", Color) = (0.2, 2.8, 1.3, 1)
        [HDR] _ColorB ("Hot Colour", Color) = (3, 6, 5, 1)
        _Progress ("Progress", Range(0, 1.2)) = 1
        _Fade ("Fade", Range(0, 1)) = 1
        _Width ("Ring Width", Range(0.005, 0.3)) = 0.06
        _Scale ("Crack Scale", Float) = 6
        _Aspect ("Line Aspect (length/width)", Float) = 1
        _Seed ("Seed", Float) = 0
        _Spin ("Rune Spin", Float) = 0.4
        _AlongStart ("Line Segment Start", Float) = 0
        _AlongSize ("Line Segment Size", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off
        Offset -2, -2

        Pass
        {
            Name "Ground"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "FXCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Mode;
                half _Shape;
                half4 _ColorA;
                half4 _ColorB;
                half _Progress;
                half _Fade;
                half _Width;
                half _Scale;
                half _Aspect;
                half _Seed;
                half _Spin;
                float _AlongStart;
                float _AlongSize;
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

            half3 Shockwave(float2 c)
            {
                float r = length(c);
                float R = _Progress;
                half front = 1.0 - smoothstep(R, R + 0.012, r);
                half trail = smoothstep(R - _Width * 3.5, R, r) * front;
                half hot = smoothstep(R - _Width * 0.5, R, r) * front;
                float ang = atan2(c.y, c.x);
                half breakup = 0.45 + 0.55 * smoothstep(0.25, 0.7, FxNoise(float2(ang * 7.0 + _Seed, r * 3.0 - _Time.y * 2.0)));
                return (_ColorA.rgb * trail * breakup + _ColorB.rgb * hot) * (1.0 - smoothstep(0.85, 1.0, r));
            }

            half3 Cracks(float2 uvQuad, float2 c)
            {
                // a long line is drawn with several quads (one per piece of ground): each one shows its part of the line
                float2 uv = _Shape < 0.5 ? uvQuad : float2(uvQuad.x, _AlongStart + uvQuad.y * _AlongSize);
                float2 p = (uv - 0.5) * float2(_Scale, _Scale * _Aspect) + _Seed * 13.1;
                p += (FxNoise(p * 0.7) - 0.5) * 0.6;                    // wobbly fissures
                float e1 = FxVoronoiEdge(p);
                float e2 = FxVoronoiEdge(p * 2.4 + 5.3);
                half crack = 1.0 - smoothstep(0.0, 0.1, e1);
                half fine = (1.0 - smoothstep(0.0, 0.05, e2)) * 0.55;
                half core = 1.0 - smoothstep(0.0, 0.035, e1);

                half mask;
                half under;
                if (_Shape < 0.5)
                {
                    float r = length(c);
                    mask = 1.0 - smoothstep(_Progress - 0.12, _Progress, r);
                    mask *= 1.0 - smoothstep(0.7, 1.0, r);
                    under = (1.0 - r) * mask * 0.5;
                    fine *= 1.0 - smoothstep(0.2, 0.75, r);             // fine cracks only near the centre
                }
                else
                {
                    float along = uv.y;
                    float side = abs(uv.x - 0.5) * 2.0;
                    mask = 1.0 - smoothstep(_Progress - 0.04, _Progress, along);
                    float width = lerp(1.0, 0.35, along);               // narrower towards the end
                    mask *= 1.0 - smoothstep(width * 0.55, width, side);
                    under = (1.0 - side) * mask;
                    // a bright jagged fissure along the middle of the line
                    float wobble = (FxNoise(float2(along * 14.0 + _Seed, 0.5)) - 0.5) * 0.25;
                    half spine = 1.0 - smoothstep(0.02, 0.07, abs(side * sign(uv.x - 0.5) - wobble));
                    core = max(core, spine * mask);
                    crack = max(crack, spine);
                }
                half lines = max(crack, fine) * mask;
                return _ColorA.rgb * lines * 1.3 + _ColorB.rgb * core * mask + _ColorA.rgb * under * 0.25;
            }

            half3 Runes(float2 c)
            {
                float r = length(c);
                float a0 = atan2(c.y, c.x);                               // fixed angle (for the sweep)
                float a = a0 + _Time.y * _Spin;                            // turning angle
                const float TAU = 6.2831853;

                half rings = FxLine(r, 0.95, 0.018) + FxLine(r, 0.89, 0.010) + FxLine(r, 0.62, 0.012)
                           + FxLine(r, 0.56, 0.008) + FxLine(r, 0.22, 0.012);
                // ticks between the two outer rings
                half ticks = step(0.89, r) * step(r, 0.95) * step(frac(a / TAU * 72.0), 0.18);
                // glyph band: little bars and dots of random lengths
                float cellA = a / TAU * 28.0;
                float id = floor(cellA);
                float h1 = FxHash21(float2(id, 3.0 + _Seed));
                float fa = frac(cellA);
                half glyph = step(0.66, r) * step(r, 0.85) * step(0.25, fa) * step(fa, 0.75)
                           * step(abs(r - 0.755), 0.02 + 0.07 * h1) * step(0.25, h1);
                half dots = step(length(float2((fa - 0.5) * 0.6, r - 0.79)), 0.018) * step(h1, 0.25);
                // two triangles (hexagram) inscribed in r = 0.56, turning the other way
                float b = -a0 + _Time.y * _Spin * 1.5;
                float seg = TAU / 3.0;
                float k1 = cos(seg * 0.5) / cos(fmod(b + TAU * 4.0, seg) - seg * 0.5);
                float k2 = cos(seg * 0.5) / cos(fmod(b + seg * 0.5 + TAU * 4.0, seg) - seg * 0.5);
                half tri = FxLine(r, 0.56 * k1, 0.012) + FxLine(r, 0.56 * k2, 0.012);
                tri *= step(r, 0.57);

                half pattern = saturate(rings + ticks + glyph + dots + tri);
                half sweep = step(frac(a0 / TAU + 0.5), _Progress);      // drawn like a pen stroke
                half pulse = 0.75 + 0.25 * sin(_Time.y * 6.0 - r * 10.0);
                half glow = (1.0 - smoothstep(0.0, 1.0, r)) * 0.18;
                return (_ColorA.rgb * pattern * pulse + _ColorB.rgb * pattern * 0.35) * sweep + _ColorA.rgb * glow * saturate(_Progress);
            }

            half4 frag (Varyings input) : SV_Target
            {
                float2 c = input.uv * 2.0 - 1.0;
                half3 col;
                if (_Mode < 0.5) col = Shockwave(c);
                else if (_Mode < 1.5) col = Cracks(input.uv, c);
                else col = Runes(c);
                return half4(col * _Fade, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
