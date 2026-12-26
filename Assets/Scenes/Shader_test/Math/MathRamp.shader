Shader "Math/Ramp"
{
    Properties
    {
        _MainTex("Texture", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1,1,1,1)
        _Min("Min", Float) = 0             
        _Max("Max", Float) = 35.0     
        _toMin("Min", Float) = 0    
        _toMax("Max", Float) = 35.0 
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
    
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _BaseColor;

                half _Min;
                half _Max;
                half _toMin;
                half _toMax;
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

            float remapTo01_safe(float min, float max, float value)
            {
                float range = max - min;
                float safe = step(0.00001f, range) * range + 0.00001f;
                return saturate((value - min) / safe);
            }

            float remapTo01_fast(float min, float max, float value)
            {
                return saturate((value - min) / (max - min));
            }

            float remap(float OldMin, float OldMax, float NewMin, float NewMax, float value) 
            {
                return NewMin + (value - OldMin) * (NewMax - NewMin) / (OldMax - OldMin);

                //float t = (value - OldMin) / (OldMax - OldMin);
                //return lerp(NewMin, NewMax, t);
            }


            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float2 uv = input.uv;

                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * _BaseColor;

                float valueA = remapTo01_fast(_Min, _Max, uv.x);
                float valueB = lerp(_Min, _Max, uv.x);
                float valueC = remap(_Min, _Max, _toMin, _toMax, uv.x);

                color.r *= valueA;
                color.g *= valueB;
                color.b *= valueC;

                return color;
            }

            ENDHLSL
        }
    }
}