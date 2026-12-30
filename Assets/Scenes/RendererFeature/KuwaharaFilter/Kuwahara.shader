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
            int _KernelSize;

            float luminance(float3 color) {
                return dot(color, float3(0.299f, 0.587f, 0.114f));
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
                    //float count = dot(q, 1);
                    //return BlendKuwahara(i.texcoord, saturate(float4((q1.rgb * q.x + q2.rgb * q.y + q3.rgb * q.z + q4.rgb * q.w) / count , 1.0f)));
                else
                    return BlendKuwahara(i.texcoord, saturate(float4(q1.rgb * q.x + q2.rgb * q.y + q3.rgb * q.z + q4.rgb * q.w, 1.0f)));
            }
            ENDHLSL
        }
    }
}