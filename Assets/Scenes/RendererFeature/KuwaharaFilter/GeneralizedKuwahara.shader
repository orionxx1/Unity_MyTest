Shader "Hidden/GeneralizedKuwahara" {
    Properties {
        _MainTex ("Texture", 2D) = "white" {}
    }

    SubShader {
        Cull Off ZWrite Off ZTest Always

        HLSLINCLUDE

        #include_with_pragmas "KuwaharaBlit.hlsl"
        int _KernelSize;
        float _Hardness, _Q, _ZeroCrossing, _Zeta;

        ENDHLSL
        
        Pass {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment fp
            #include_with_pragmas "KuwaharaSectorFilter.hlsl"

            float4 fp(Varyings i) : SV_Target {
                int radius = max(1, _KernelSize >> 1);
                float invRadius = rcp(float(radius));
                float2x2 scale = float2x2(invRadius, 0, 0, invRadius);
                return FilterSectors(i.texcoord, int2(radius, radius), scale);
            }
            ENDHLSL
        }
    }
}