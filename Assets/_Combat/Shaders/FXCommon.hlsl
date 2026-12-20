// Shared helpers for the golem's stylized technique effects (procedural noise, no textures needed).
#ifndef FINALPROJECT_FX_COMMON
#define FINALPROJECT_FX_COMMON

float FxHash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float2 FxHash22(float2 p)
{
    float n = FxHash21(p);
    return float2(n, FxHash21(p + n * 17.17));
}

// Smooth value noise in [0,1]
float FxNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = FxHash21(i);
    float b = FxHash21(i + float2(1, 0));
    float c = FxHash21(i + float2(0, 1));
    float d = FxHash21(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float FxFbm(float2 p)
{
    float s = 0.0;
    float a = 0.5;
    [unroll] for (int k = 0; k < 4; k++)
    {
        s += a * FxNoise(p);
        p = p * 2.03 + 1.7;
        a *= 0.5;
    }
    return s;
}

// Distance to the nearest Voronoi cell border (F2 - F1): ~0 on the cracks, bigger inside the cells
float FxVoronoiEdge(float2 p)
{
    float2 n = floor(p);
    float2 f = frac(p);
    float f1 = 8.0;
    float f2 = 8.0;
    [unroll] for (int j = -1; j <= 1; j++)
    [unroll] for (int i = -1; i <= 1; i++)
    {
        float2 g = float2(i, j);
        float2 o = FxHash22(n + g);
        float2 r = g + o - f;
        float d = dot(r, r);
        if (d < f1) { f2 = f1; f1 = d; }
        else if (d < f2) { f2 = d; }
    }
    return sqrt(f2) - sqrt(f1);
}

// Thin line of width w centred on value c
float FxLine(float x, float c, float w)
{
    return 1.0 - smoothstep(w * 0.5, w, abs(x - c));
}

#endif
