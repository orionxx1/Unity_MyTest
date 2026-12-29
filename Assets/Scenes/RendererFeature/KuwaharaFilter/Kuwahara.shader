Shader "Hidden/Kuwahara" {
    Properties {
        _MainTex ("Texture", 2D) = "white" {}
    }

    SubShader {
        Cull Off ZWrite Off ZTest Always

        Pass {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment fp

            #include_with_pragmas "KuwaharaBlit.hlsl"
            int _KernelSize, _MinKernelSize, _AnimateSize, _AnimateOrigin;
            float _SizeAnimationSpeed, _NoiseFrequency;

            float luminance(float3 color) {
                return dot(color, float3(0.299f, 0.587f, 0.114f));
            }

            float hash(uint n) {
                // integer hash copied from Hugo Elias
                n = (n << 13U) ^ n;
                n = n * (n * n * 15731U + 0x789221U) + 0x1376312589U;
                return float(n & uint(0x7fffffffU)) / float(0x7fffffff);
            }

            // Returns avg color in .rgb, std in .a
            float4 SampleQuadrant(float2 uv, int x1, int x2, int y1, int y2, float n) {
                float luminance_sum = 0.0f;
                float luminance_sum2 = 0.0f;
                float3 col_sum = 0.0f;

                [loop]
                for (int x = x1; x <= x2; ++x) {
                    [loop]
                    for (int y = y1; y <= y2; ++y) {
                        float3 pixel = SampleSource(uv + float2(x, y) * _KuwaharaTexelSize.xy).rgb;
                        float l = luminance(pixel);
                        luminance_sum += l;
                        luminance_sum2 += l * l;
                        col_sum += saturate(pixel);
                    }
                }

                float mean = luminance_sum / n;
                float std = abs(luminance_sum2 / n - mean * mean);

                return float4(col_sum / n, std);
            }

            float4 fp(Varyings i) : SV_Target {
                if (_AnimateSize) {
                    uint seed = floor(i.texcoord.y * _KuwaharaTexelSize.w);
                    float kernelRange = (sin(_Time.y * _SizeAnimationSpeed + hash(seed) * _NoiseFrequency) * 0.5f + 0.5f) * (_KernelSize - _MinKernelSize) + _MinKernelSize;
                    int minKernelSize = floor(kernelRange);
                    int maxKernelSize = ceil(kernelRange);
                    float t = frac(kernelRange);

                    float windowSize = 2.0f * minKernelSize + 1;
                    int quadrantSize = int(ceil(windowSize / 2.0f));
                    int numSamples = quadrantSize * quadrantSize;

                    float4 q1 = SampleQuadrant(i.texcoord, -minKernelSize, 0, -minKernelSize, 0, numSamples);
                    float4 q2 = SampleQuadrant(i.texcoord, 0, minKernelSize, -minKernelSize, 0, numSamples);
                    float4 q3 = SampleQuadrant(i.texcoord, 0, minKernelSize, 0, minKernelSize, numSamples);
                    float4 q4 = SampleQuadrant(i.texcoord, -minKernelSize, 0, 0, minKernelSize, numSamples);

                    float minstd = min(q1.a, min(q2.a, min(q3.a, q4.a)));
                    int4 q = float4(q1.a, q2.a, q3.a, q4.a) == minstd;
    
                    float4 result1 = 0;
                    if (dot(q, 1) > 1)
                        result1 = saturate(float4((q1.rgb + q2.rgb + q3.rgb + q4.rgb) / 4.0f, 1.0f));
                    else
                        result1 = saturate(float4(q1.rgb * q.x + q2.rgb * q.y + q3.rgb * q.z + q4.rgb * q.w, 1.0f));

                    windowSize = 2.0f * maxKernelSize + 1;
                    quadrantSize = int(ceil(windowSize / 2.0f));
                    numSamples = quadrantSize * quadrantSize;

                    q1 = SampleQuadrant(i.texcoord, -maxKernelSize, 0, -maxKernelSize, 0, numSamples);
                    q2 = SampleQuadrant(i.texcoord, 0, maxKernelSize, -maxKernelSize, 0, numSamples);
                    q3 = SampleQuadrant(i.texcoord, 0, maxKernelSize, 0, maxKernelSize, numSamples);
                    q4 = SampleQuadrant(i.texcoord, -maxKernelSize, 0, 0, maxKernelSize, numSamples);

                    minstd = min(q1.a, min(q2.a, min(q3.a, q4.a)));
                    q = float4(q1.a, q2.a, q3.a, q4.a) == minstd;
    
                    float4 result2 = 0;
                    if (dot(q, 1) > 1)
                        result2 = saturate(float4((q1.rgb + q2.rgb + q3.rgb + q4.rgb) / 4.0f, 1.0f));
                    else
                        result2 = saturate(float4(q1.rgb * q.x + q2.rgb * q.y + q3.rgb * q.z + q4.rgb * q.w, 1.0f));

                    return BlendKuwahara(i.texcoord, lerp(result1, result2, t));
                } else {
                    float windowSize = 2.0f * _KernelSize + 1;
                    int quadrantSize = int(ceil(windowSize / 2.0f));
                    int numSamples = quadrantSize * quadrantSize;


                    float4 q1 = SampleQuadrant(i.texcoord, -_KernelSize, 0, -_KernelSize, 0, numSamples);
                    float4 q2 = SampleQuadrant(i.texcoord, 0, _KernelSize, -_KernelSize, 0, numSamples);
                    float4 q3 = SampleQuadrant(i.texcoord, 0, _KernelSize, 0, _KernelSize, numSamples);
                    float4 q4 = SampleQuadrant(i.texcoord, -_KernelSize, 0, 0, _KernelSize, numSamples);

                    float minstd = min(q1.a, min(q2.a, min(q3.a, q4.a)));
                    int4 q = float4(q1.a, q2.a, q3.a, q4.a) == minstd;
    
                    if (dot(q, 1) > 1)
                        return BlendKuwahara(i.texcoord, saturate(float4((q1.rgb + q2.rgb + q3.rgb + q4.rgb) / 4.0f, 1.0f)));
                    else
                        return BlendKuwahara(i.texcoord, saturate(float4(q1.rgb * q.x + q2.rgb * q.y + q3.rgb * q.z + q4.rgb * q.w, 1.0f)));
                }
            }
            ENDHLSL
        }
    }
}