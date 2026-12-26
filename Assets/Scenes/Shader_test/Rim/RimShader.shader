Shader "Custom/RimShader"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (0.5, 0.5, 0.5, 1)
        [HDR] _RimColor ("Rim Color", Color) = (0, 0.5, 1, 1)

        _RimOffsetX("RimOffsetX", float) = 1
        _RimOffsetY("RimOffsetY", float) = 1
    }
    
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForward"
            }
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityGBuffer.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;  
                float2 uv : TEXCOORD0;
                float3 normalOS : NORMAL;      
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                
                float3 normalWS : TEXCOORD2;    
                float3 viewDirWS : TEXCOORD3;   
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _RimColor; 
                half _RimOffsetX;
                half _RimOffsetY;
            CBUFFER_END

            Varyings vert (Attributes input)
            {
                Varyings output;
                
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                
                output.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                
                VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS);
                
                output.normalWS = normalInput.normalWS;
                output.viewDirWS = GetWorldSpaceNormalizeViewDir(vertexInput.positionWS);

                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                half4 col = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * _Color;

                
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 screenUV_B = screenUV + float2(_RimOffsetX, _RimOffsetY) * 0.01;
                       
                //float rawDepth_A = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_PointClamp, screenUV).x;
                //float rawDepth_A = SAMPLE_TEXTURE2D_X(_CameraDepthTexture, sampler_PointClamp, screenUV).x;
                //float rawDepth_A = SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, screenUV, 0 ).x;
                float rawDepth_A = SAMPLE_TEXTURE2D(_CameraDepthTexture, sampler_PointClamp, screenUV).x;
                float rawDepth_B = SampleSceneDepth(screenUV_B);
                float4 RimColor = step(0.01, saturate(rawDepth_A - rawDepth_B)) * _RimColor;

                col += RimColor;

                return col;
            }
            ENDHLSL
        }
    
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}