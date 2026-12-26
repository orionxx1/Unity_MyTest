#ifndef NOISE_INCLUDED
#define NOISE_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Hash.hlsl"

// Hermite [0,1] 插值权重
float2 NoiseSmoothStep(float2 f)
{
    return f * f * (3.0 - 2.0 * f);
}

float Noise1D(float x)
{
    float i = floor(x);
    float f = frac(x);
    float u = f * f * (3.0 - 2.0 * f);
    return lerp(hash11(i), hash11(i + 1.0), u);
}

// 单纯 Value 噪声（晶格 hash + 双线性）
float ValueNoise(float2 uv)
{
    float2 intPos = floor(uv);
    float2 fracPos = frac(uv);
    float2 u = NoiseSmoothStep(fracPos);

    float va = hash21(intPos + float2(0.0, 0.0));
    float vb = hash21(intPos + float2(1.0, 0.0));
    float vc = hash21(intPos + float2(0.0, 1.0));
    float vd = hash21(intPos + float2(1.0, 1.0));

    float k0 = va;
    float k1 = vb - va;
    float k2 = vc - va;
    float k4 = va - vb - vc + vd;
    return k0 + k1 * u.x + k2 * u.y + k4 * u.x * u.y;
}

// 梯度 / Perlin 噪声（hash22Gradient 作方向）
float PerlinNoise(float2 uv)
{
    float2 intPos = floor(uv);
    float2 fracPos = frac(uv);
    float2 u = NoiseSmoothStep(fracPos);

    float2 ga = hash22Gradient(intPos + float2(0.0, 0.0));
    float2 gb = hash22Gradient(intPos + float2(1.0, 0.0));
    float2 gc = hash22Gradient(intPos + float2(0.0, 1.0));
    float2 gd = hash22Gradient(intPos + float2(1.0, 1.0));

    float va = dot(ga, fracPos - float2(0.0, 0.0));
    float vb = dot(gb, fracPos - float2(1.0, 0.0));
    float vc = dot(gc, fracPos - float2(0.0, 1.0));
    float vd = dot(gd, fracPos - float2(1.0, 1.0));

    return va + u.x * (vb - va) + u.y * (vc - va) + u.x * u.y * (va - vb - vc + vd);
}

// 与 Perlin 同族，输出约 [0, 1]
float GradientNoise(float2 UV, float Scale)
{
    return PerlinNoise(UV * Scale) * 0.5 + 0.5;
}

float NoiseFbm(float2 uv, int octaves, float baseScale, bool scaleDividesByOctaveFreq)
{
    float value = 0.0;
    float amplitude = 0.5;
    float freq = 1.0;

    for (int i = 0; i < octaves; i++)
    {
        float2 sampleUv = scaleDividesByOctaveFreq ? (uv * baseScale / freq) : (uv * baseScale);
        value += amplitude * ValueNoise(sampleUv);

        freq *= 2.0;
        if (!scaleDividesByOctaveFreq)
            uv *= 2.0;
        amplitude *= 0.5;
    }
    return value;
}

float FBMValueNoise(float2 uv)
{
    return NoiseFbm(uv, 4, 1.0, false);
}

float SimpleNoise(float2 UV, float Scale)
{
    return NoiseFbm(UV, 3, Scale, true);
}

// --- Simplex（Ashima）---
float3 NoisePermute(float3 x)
{
    return fmod(((x * 34.0) + 1.0) * x, 289.0);
}

float snoise(float2 v)
{
    const float4 C = float4(0.211324865405187, 0.366025403784439, -0.577350269189626, 0.024390243902439);
    float2 i = floor(v + dot(v, C.yy));
    float2 x0 = v - i + dot(i, C.xx);
    float2 i1 = (x0.x > x0.y) ? float2(1.0, 0.0) : float2(0.0, 1.0);
    float4 x12 = x0.xyxy + C.xxzz;
    x12.xy -= i1;
    i = fmod(i, 289.0);
    float3 p = NoisePermute(NoisePermute(i.y + float3(0.0, i1.y, 1.0)) + i.x + float3(0.0, i1.x, 1.0));
    float3 m = lerp(0.5 - float3(dot(x0, x0), dot(x12.xy, x12.xy), dot(x12.zw, x12.zw)), 0.0, 0);
    m = m * m;
    m = m * m;
    float3 x = 2.0 * frac(p * C.www) - 1.0;
    float3 h = abs(x) - 0.5;
    float3 ox = floor(x + 0.5);
    float3 a0 = x - ox;
    m *= 1.79284291400159 - 0.85373472095314 * (a0 * a0 + h * h);
    float3 g;
    g.x = a0.x * x0.x + h.x * x0.y;
    g.yz = a0.yz * x12.xz + h.yz * x12.yw;
    return 130.0 * dot(m, g);
}

// --- Voronoi：基于 hash22 的距离场（单参数） ---
float VoronoiNoise(float2 uv)
{
    float dist = 16.0;
    float2 intPos = floor(uv);
    float2 fracPos = frac(uv);

    for (int x = -1; x <= 1; x++)
    {
        for (int y = -1; y <= 1; y++)
        {
            float2 cell = float2(x, y);
            float d = distance(hash22(intPos + cell) + cell, fracPos);
            dist = min(dist, d);
        }
    }
    return dist;
}

// --- Voronoi：Unity Shader Graph 风格（密度 + 特征向量） ---
float2 VoronoiFeatureVector(float2 uv, float offset)
{
    float2x2 m = float2x2(15.27, 47.63, 99.41, 89.98);
    uv = frac(sin(mul(uv, m)) * 46839.32);
    return float2(sin(uv.y * offset) * 0.5 + 0.5, cos(uv.x * offset) * 0.5 + 0.5);
}

float VoronoiNoise(float2 UV, float AngleOffset, float CellDensity, out float Cells)
{
    float2 g = floor(UV * CellDensity);
    float2 f = frac(UV * CellDensity);
    float3 res = float3(8.0, 0.0, 0.0);

    UNITY_UNROLL
    for (int y = -1; y <= 1; y++)
    {
        UNITY_UNROLL
        for (int x = -1; x <= 1; x++)
        {
            float2 lattice = float2(x, y);
            float2 offset = VoronoiFeatureVector(lattice + g, AngleOffset);
            float d = distance(lattice + offset, f);
            if (d < res.x)
            {
                res = float3(d, offset.x, offset.y);
                Cells = res.y;
            }
        }
    }
    return res.x;
}

float3 VoronoiID(float2 uv, float randomness)
{
    float2 iuv = floor(uv);
    float2 fuv = frac(uv);

    float minDist = 1.0;
    float3 minColor = float3(0.0, 0.0, 0.0);

    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            float2 neighbor = float2(x, y);
            float3 rand = hash23(iuv + neighbor);
            float2 p = lerp(neighbor, neighbor + rand.xy, randomness);
            float dist = length(p - fuv);

            if (dist < minDist)
            {
                minDist = dist;
                minColor = rand;
            }
        }
    }
    return saturate(minColor);
}

#endif