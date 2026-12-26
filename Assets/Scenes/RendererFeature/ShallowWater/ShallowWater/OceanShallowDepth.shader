Shader "Ocean/ShallowDepth"
{
    SubShader
    {
        Tags 
        { 
            "RenderType" = "Opaque" 
            "Queue" = "Geometry" 
            "RenderPipeline" = "UniversalPipeline"
        }
        
        Pass
        {
            Name "ShallowDepth"
            Tags { "LightMode"="UniversalForward" }

            ColorMask R 
            ZWrite On
            ZTest LEqual
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            
            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float depth : TEXCOORD0;
            };
            float4 _ShallowWaterMatParams; 
            
            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = vertexInput.positionCS;
                float3 positionVS = TransformWorldToView(vertexInput.positionWS);
                
                output.depth = -positionVS.z;

                return output;
            }
            
            half4 frag(Varyings input) : SV_Target
            {
                float depth = input.depth;
                float farClip = _ShallowWaterMatParams.z;
                
                if(farClip <= 0.0001) farClip = 1.0;
                depth = clamp(depth, 0, farClip);
                float linearDepth01 = depth / farClip;

                return half4(linearDepth01, 0, 0, 1);
            }
            ENDHLSL
        }
    }
}