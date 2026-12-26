Shader "custom/TransitionShader"
{
    Properties
    {
        _MainTex("Texture", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1,1,1,1)
        _speed("速度", float) = 1
        _distortPow("扭曲非线性强度", Range(0,5)) = 2
        _distortIntensity("扭曲强度", Range(0,20)) = 2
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
        
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS

            #pragma multi_compile _ _ENABLE_SHALLOWWATER_HEIGHT
            #pragma multi_compile _ _ENABLE_SHALLOWWATER_NORMAL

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
                float4 _BaseColor;
                float _speed;
                half _distortPow;
                half _distortIntensity;
            CBUFFER_END

            #define SQRT5  0.7071 // sqrt(0.5)
            #define SQRT5RECIPROCAL  1.4142 // 1 / sqrt(0.5)

            float2 UVrotate(float2 uv, float2 center, float rotationAngle)
	        {
	            uv -= center;
	    
	            float sinAngle = sin(rotationAngle);
	            float cosAngle = cos(rotationAngle);
	    
	            float2 rotatedUV;
	            rotatedUV.x = uv.x * cosAngle - uv.y * sinAngle;
	            rotatedUV.y = uv.x * sinAngle + uv.y * cosAngle;
	    
	            return rotatedUV + center;
	        }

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

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float2 uv = input.uv;

                float time = _Time.y * _speed;
                float p1 = frac(time);
                float p2 = frac(time + 0.5);
                float blendFactor = abs(p1 * 2 - 1);

                float distortFactor = SQRT5 - distance(uv - 0.5, half3(0,0,0));
                distortFactor = pow(distortFactor * SQRT5RECIPROCAL, _distortPow) * _distortIntensity;  

                half distort1 = distortFactor * p1;
                half distort2 = distortFactor * p2;

                half2 center = half2(0.5 ,0.5);
                half2 flowMapUV1 = UVrotate(uv, center, distort1);
                half2 flowMapUV2 = UVrotate(uv, center, distort2);

                half4 color1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, flowMapUV1);
                half4 color2 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, flowMapUV2);

                half4 color = lerp(color1, color2, blendFactor);

                return color;
            }

            ENDHLSL
        }
    }
}