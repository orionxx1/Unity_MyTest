#ifndef KUWAHARA_SECTOR_FILTER_INCLUDED
#define KUWAHARA_SECTOR_FILTER_INCLUDED

#pragma multi_compile_local_fragment _ KUWAHARA_SPARSE
#pragma multi_compile_local_fragment _ KUWAHARA_SYMMETRY

// Sector k+4 faces the opposite direction to sector k.
float4 AxisWeights(float2 p, float zeta, float eta)
{
    float2 axis = zeta - eta * p.xy * p.xy;
    float4 w = max(0.0, axis.xyxy + float4(p.y, -p.x, -p.y, p.x));
    return w * w;
}

struct SectorMoments
{
    float4 color[8];  // Weighted RGB and total weight.
    float3 square[8];
};

void AddSample(inout SectorMoments stats, float2 uv, int2 offset, float2 p, float eta)
{
    float2 delta = offset * _KuwaharaTexelSize.xy;
    float3 c = saturate(SampleSource(uv + delta).rgb);
    float4 even = AxisWeights(p, _Zeta, eta);
    float2 diagonal = (sqrt(2.0) * 0.5) * float2(p.x - p.y, p.x + p.y);
    float4 odd = AxisWeights(diagonal, _Zeta, eta);
    float sum = even.x + even.y + even.z + even.w + odd.x + odd.y + odd.z + odd.w;
    float g = exp(-3.125 * dot(diagonal, diagonal)) / max(sum, 1e-8);
    float weights[8] = {even.x, odd.x, even.y, odd.y, even.z, odd.z, even.w, odd.w};

    #if defined(KUWAHARA_SYMMETRY)
        // Only geometry is shared. Opposite taps still read different source colors.
        float3 opposite = saturate(SampleSource(uv - delta).rgb);
    #endif

    [unroll]
    for (int k = 0; k < 8; ++k)
    {
        float w = weights[k] * g;
        stats.color[k] += float4(c * w, w);
        stats.square[k] += c * c * w;
        #if defined(KUWAHARA_SYMMETRY)
            int other = (k + 4) & 7;
            stats.color[other] += float4(opposite * w, w);
            stats.square[other] += opposite * opposite * w;
        #endif
    }
}

float4 FilterSectors(float2 uv, int2 bounds, float2x2 transform)
{
    float sine = sin(_ZeroCrossing);
    float eta = (_Zeta + cos(_ZeroCrossing)) / (sine * sine);
    SectorMoments stats = (SectorMoments)0;
    int firstRow = -bounds.y;

    #if defined(KUWAHARA_SYMMETRY)
        // Center belongs equally to all eight sectors. Visit it exactly once.
        float3 center = saturate(SampleSource(uv).rgb);
        [unroll]
        for (int sector = 0; sector < 8; ++sector)
        {
            stats.color[sector] = float4(center, 1) * 0.125;
            stats.square[sector] = center * center * 0.125;
        }
        firstRow = 0;
    #endif

    #if defined(KUWAHARA_SPARSE)
        const int strideX = 2;
    #else
        const int strideX = 1;
    #endif

    [loop]
    for (int y = firstRow; y <= bounds.y; ++y)
    {
        int firstColumn = -bounds.x;
        #if defined(KUWAHARA_SPARSE)
            // Keep x+y even, including the center, regardless of radius.
            firstColumn += (bounds.x + abs(y)) & 1;
        #endif
        #if defined(KUWAHARA_SYMMETRY)
            // The other half of this row comes from the opposite taps.
            if (y == 0)
                firstColumn = strideX;
        #endif

        [loop]
        for (int x = firstColumn; x <= bounds.x; x += strideX)
        {
            int2 offset = int2(x, y);
            float2 p = mul(transform, float2(offset));
            #if defined(KUWAHARA_ELLIPSE)
                if (dot(p, p) > 0.25)
                    continue;
            #endif
            AddSample(stats, uv, offset, p, eta);
        }
    }

    float4 result = 0;
    [unroll]
    for (int k = 0; k < 8; ++k)
    {
        float4 m = stats.color[k];
        float3 mean = m.rgb / m.w;
        float3 variance = abs(stats.square[k] / m.w - mean * mean);
        float sigma2 = variance.r + variance.g + variance.b;
        float h = 1.0 / (1.0 + pow(abs(_Hardness * 1000.0 * sigma2), 0.5 * _Q));
        result += float4(mean * h, h);
    }
    if (result.w <= 0)
        return SampleSource(uv);
    return BlendKuwahara(uv, saturate(result / result.w));
}
#endif
