Shader "Hidden/AnisotropicKuwahara" {
    Properties {
        _MainTex ("Texture", 2D) = "white" {}
    }

    SubShader {
        Cull Off ZWrite Off ZTest Always

        HLSLINCLUDE

        #include_with_pragmas "KuwaharaBlit.hlsl"
        sampler2D _TFM;
        int _KernelSize;
        float _Hardness, _Q, _Alpha, _ZeroCrossing, _Zeta;

        float gaussian(float sigma, float pos) {
            return (1.0f / sqrt(6.28318530718f * sigma * sigma)) * exp(-(pos * pos) / (2.0f * sigma * sigma));
        }

        ENDHLSL

        // Calculate Eigenvectors
        Pass {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment fp

            float4 fp(Varyings i) : SV_Target {
                float2 d = _KuwaharaTexelSize.xy;

                float3 Sx = (
                    1.0f * SampleSource(i.texcoord + float2(-d.x, -d.y)).rgb +
                    2.0f * SampleSource(i.texcoord + float2(-d.x,  0.0)).rgb +
                    1.0f * SampleSource(i.texcoord + float2(-d.x,  d.y)).rgb +
                    -1.0f * SampleSource(i.texcoord + float2(d.x, -d.y)).rgb +
                    -2.0f * SampleSource(i.texcoord + float2(d.x,  0.0)).rgb +
                    -1.0f * SampleSource(i.texcoord + float2(d.x,  d.y)).rgb
                ) / 4.0f;

                float3 Sy = (
                    1.0f * SampleSource(i.texcoord + float2(-d.x, -d.y)).rgb +
                    2.0f * SampleSource(i.texcoord + float2( 0.0, -d.y)).rgb +
                    1.0f * SampleSource(i.texcoord + float2( d.x, -d.y)).rgb +
                    -1.0f * SampleSource(i.texcoord + float2(-d.x, d.y)).rgb +
                    -2.0f * SampleSource(i.texcoord + float2( 0.0, d.y)).rgb +
                    -1.0f * SampleSource(i.texcoord + float2( d.x, d.y)).rgb
                ) / 4.0f;

   
                return float4(dot(Sx, Sx), dot(Sy, Sy), dot(Sx, Sy), 1.0f);
            }
            ENDHLSL
        }

        // Blur Pass 1
        Pass {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment fp

            float4 fp(Varyings i) : SV_Target {
                int kernelRadius = 5;

                float4 col = 0;
                float kernelSum = 0.0f;

                for (int x = -kernelRadius; x <= kernelRadius; ++x) {
                    float4 c = SampleSource(i.texcoord + float2(x, 0) * _KuwaharaTexelSize.xy);
                    float gauss = gaussian(2.0f, x);

                    col += c * gauss;
                    kernelSum += gauss;
                }

                return col / kernelSum;
            }
            ENDHLSL
        }

        // Blur Pass 2
        Pass {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment fp

            float4 fp(Varyings i) : SV_Target {
                int kernelRadius = 5;

                float4 col = 0;
                float kernelSum = 0.0f;

                for (int y = -kernelRadius; y <= kernelRadius; ++y) {
                    float4 c = SampleSource(i.texcoord + float2(0, y) * _KuwaharaTexelSize.xy);
                    float gauss = gaussian(2.0f, y);

                    col += c * gauss;
                    kernelSum += gauss;
                }

                float3 g = col.rgb / kernelSum;

                float delta = length(float2(g.y - g.x, 2.0f * g.z));
                float lambda1 = 0.5f * (g.y + g.x + delta);
                float lambda2 = 0.5f * (g.y + g.x - delta);

                float2 v = float2(lambda1 - g.x, -g.z);
                float2 t = length(v) > 0.0 ? normalize(v) : float2(0.0f, 1.0f);
                float phi = -atan2(t.y, t.x);

                float A = (lambda1 + lambda2 > 0.0f) ? (lambda1 - lambda2) / (lambda1 + lambda2) : 0.0f;
   
                return float4(t, phi, A);
            }
            ENDHLSL
        }

        // Apply Kuwahara Filter
        Pass {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment fp
            #define KUWAHARA_ELLIPSE
            #include_with_pragmas "KuwaharaSectorFilter.hlsl"

            float4 fp(Varyings i) : SV_Target {
                float alpha = _Alpha;
                float4 t = tex2Dlod(_TFM, float4(i.texcoord, 0, 0));

                int kernelRadius = max(1, _KernelSize >> 1);
                float a = float((kernelRadius)) * clamp((alpha + t.w) / alpha, 0.1f, 2.0f);
                float b = float((kernelRadius)) * clamp(alpha / (alpha + t.w), 0.1f, 2.0f);
   
                float cos_phi = cos(t.z);
                float sin_phi = sin(t.z);

                float2x2 R = {cos_phi, -sin_phi,
                              sin_phi, cos_phi};

                float2x2 S = {0.5f / a, 0.0f,
                              0.0f, 0.5f / b};

                float2x2 SR = mul(S, R);

                int max_x = int(sqrt(a * a * cos_phi * cos_phi + b * b * sin_phi * sin_phi));
                int max_y = int(sqrt(a * a * sin_phi * sin_phi + b * b * cos_phi * cos_phi));

                return FilterSectors(i.texcoord, int2(max_x, max_y), SR);
            }
            ENDHLSL
        }
    }
}