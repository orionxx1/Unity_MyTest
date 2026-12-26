Shader "custom/AlphaDither"
{
    Properties
    {
        _MainTex("Texture", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1,1,1,1)
        _AlphaClipThreshold ("完全裁切阈值", Range(0, 1)) = 0.5

        _Fade ("Fade, -0.5 Hidden / 0.5 Visible", Range(0, 1)) = 0.5

        [Space]
        [Toggle]_DistanceAlphaDither ("距离点阵半透", Float) = 0
        _MinDistance        ("Min Distance", Float) = 0             // 开始应用裁剪的最小距离（小于此距离使用最大裁剪）
        _MaxDistance        ("Max Distance", Float) = 35.0          // 停止应用裁剪的最大距离（大于此距离使用最小裁剪）
        _MinCutoff          ("Min Cutoff", Range(0.0, 1.0)) = 0.0   // 最大距离时的最小裁剪值
        _MaxCutoff          ("Max Cutoff", Range(0.0, 1.0)) = 1.0   // 最小距离时的最大裁剪值
        _DistanceFadePower  ("Distance Fade Pow", Float) = 1.0      // 距离过渡的曲线强度（值越大过渡越陡峭)
    }
    
    SubShader
    {
        Tags 
        { 
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
        }
        
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        //Blend One Zero

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWorld : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_ShallowWaterNormalRT);
            SAMPLER(sampler_ShallowWaterNormalRT);
    
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _BaseColor;
                half _Fade;
                half _AlphaClipThreshold;

                // Sail_On
                half _DistanceAlphaDither;
                half _MinDistance;
                half _MaxDistance;
                half _MinCutoff;
                half _MaxCutoff;
                half _DistanceFadePower;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
        
                VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
                output.posWorld = vertexInput.positionWS;
                output.positionCS = vertexInput.positionCS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.texcoord, _MainTex);
        
                return output;
            }

            float InterleavedGradientNoise(float2 positionCSxy)
            {
                return frac(52.9829189 * frac(dot(positionCSxy, float2(0.06711056, 0.00583715))));
            }

            void ApplyDitherAlphaClip(half baseAlpha, float4 positionCS)
            {   
			    // 常规 Alpha Clip，例如树叶、破洞、透明边缘
			    clip(baseAlpha - _AlphaClipThreshold);

			    half fadeFactor = saturate(_Fade);

			    // 完全显示时，不执行 dither，避免随机斑点
			    if (fadeFactor >= 0.999h)
				    return;

			    float dither = InterleavedGradientNoise(floor(positionCS.xy));

			    // 用 fadeFactor 控制整体淡出，不再让 baseAlpha 参与 dither 密度
			    clip(fadeFactor - dither);
		    }

            // 统一抖动函数 (IGN 方案)
		    float GetDither(float2 screenPos)
		    {
		       float dither = InterleavedGradientNoise(screenPos);
		       return smoothstep(0.0, 1.0, dither * 0.9 + 0.05);
		    }

            float Dither8x8Bayer( int x, int y )
            {
                const float dither[ 64 ] = {
                    1, 49, 13, 61,  4, 52, 16, 64,
                    33, 17, 45, 29, 36, 20, 48, 32,
                    9, 57,  5, 53, 12, 60,  8, 56,
                    41, 25, 37, 21, 44, 28, 40, 24,
                    3, 51, 15, 63,  2, 50, 14, 62,
                    35, 19, 47, 31, 34, 18, 46, 30,
                    11, 59,  7, 55, 10, 58,  6, 54,
                    43, 27, 39, 23, 42, 26, 38, 22};
                int r = y * 8 + x;
                return dither[r] / 64;
            }

            void Apply8x8BayerClip(half baseAlpha, float2 screenUV)
            {   
                float dither = 1.0;
                float2 ditherUV = screenUV * _ScreenParams.xy;
                dither  = Dither8x8Bayer(fmod(ditherUV.x, 8), fmod(ditherUV.y, 8));
                clip(dither - baseAlpha);
		    }


            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float2 uv = input.uv;

                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * _BaseColor;
                
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);

                // 手动裁剪
                ApplyDitherAlphaClip(color.a, input.positionCS);
                //Apply8x8BayerClip(_Fade, screenUV);


                if (_DistanceAlphaDither >= 1)
                {
                    // 距离抖动裁剪
                    float distanceToCamera = distance(input.posWorld, _WorldSpaceCameraPos);
                    
                    float distanceLerp = smoothstep(_MinDistance, _MaxDistance, distanceToCamera);
                    distanceLerp = distanceLerp;
                    distanceLerp = pow(distanceLerp + 0.000001, _DistanceFadePower);
                    
                    // 计算最终裁剪值
                    float dynamicCutoff = lerp(_MinCutoff, _MaxCutoff, distanceLerp);

                    float2  ditherUV = screenUV * _ScreenParams.xy;
                    float dither = GetDither(ditherUV);
                    clip(dither - dynamicCutoff);
                }

                return color;
            }

            ENDHLSL
        }
    }
}