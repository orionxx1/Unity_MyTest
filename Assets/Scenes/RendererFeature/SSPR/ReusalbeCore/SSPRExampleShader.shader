Shader "MobileSSPR/ExampleShader"
{
    Properties
    {
        [MainColor] _BaseColor("BaseColor", Color) = (1,1,1,1)
        [MainTexture] _BaseMap("BaseMap", 2D) = "white" {}

        _Roughness("_Roughness", range(0,1)) = 0.25 

        _SSPRIntensity("SSPRIntensity", range(0, 1)) = 1
        _SSPR_UVNoiseTex("_SSPR_UVNoiseTex", 2D) = "gray" {}
        _SSPR_NoiseIntensity("_SSPR_NoiseIntensity", range(-0.2,0.2)) = 0.0

        _UV_MoveSpeed("UV_MoveSpeed_xy（对于水流之类的东西）", Vector) = (0,0,0,0)

        _ReflectionMask("反射范围", 2D) = "white" {}
    }

    SubShader
    {
        Pass
        {
            //Tags { "LightMode"="SSPR" }
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            #include "SSPRInclude.hlsl"
            #pragma multi_compile _ _SSPR

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float2 uv           : TEXCOORD0;
            };

            struct Varyings
            {
                float2 uv           : TEXCOORD0;
                float4 screenPos    : TEXCOORD1;
                float3 posWS        : TEXCOORD2;
                float4 positionHCS  : SV_POSITION;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            
            TEXTURE2D(_SSPR_UVNoiseTex);
            SAMPLER(sampler_SSPR_UVNoiseTex);
            TEXTURE2D(_ReflectionMask);
            SAMPLER(sampler_ReflectionMask);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _SSPRIntensity;
                float4 _SSPR_UVNoiseTex_ST;
                half _SSPR_NoiseIntensity;
                float2 _UV_MoveSpeed;
                half _Roughness;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.screenPos = ComputeScreenPos(OUT.positionHCS);
                OUT.posWS = TransformObjectToWorld(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            { 
                float2 uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                float2 moveDir = _UV_MoveSpeed.xy * _Time.y;

                half3 baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv + moveDir) * _BaseColor.rgb;
                half3 EnvironmentReflection = GetGlossyEnvironmentReflection(IN.posWS, _Roughness);
                baseColor = lerp(EnvironmentReflection, baseColor, _Roughness);


                float2 noiseUV = TRANSFORM_TEX(IN.uv, _SSPR_UVNoiseTex) + moveDir;
                float2 noise = SAMPLE_TEXTURE2D(_SSPR_UVNoiseTex, sampler_SSPR_UVNoiseTex, noiseUV).xy;
                noise = noise - 0.5 ;
                noise *= _SSPR_NoiseIntensity;
                noise.x *= 0.25;
                noise.y = -abs(noise);  // y 轴始终往上偏移

                half4 resultReflection = GetResultReflection(IN.screenPos, noise);
                resultReflection.a *= _SSPRIntensity;

                // 指定的 SSPR 范围
                half reflectionMask = SAMPLE_TEXTURE2D(_ReflectionMask, sampler_ReflectionMask, IN.uv).x;

                half3 finalRGB = lerp(baseColor, resultReflection.rgb, resultReflection.a * reflectionMask);

                //finalRGB = resultReflection;

                return half4(finalRGB,1);
            }

            ENDHLSL
        }
    }
}
