Shader "Ocean/ShallowWater"
{
    Properties
    {
        _MainTex("Texture", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1,1,1,1)
        _ShallowIntensity("Shallow Intensity", Range(0.0, 3.0)) = 1
        
    }
    
    HLSLINCLUDE
    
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
        float _ShallowIntensity;
        float4 _SWMatParamse;
        int _ShallowWaterSize;
        float3 _TargetPosWS;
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

    half4 frag(Varyings input) : SV_Target
    {
        UNITY_SETUP_INSTANCE_ID(input);

        half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * _BaseColor;
        float3 normalWS = input.normalWS;

        #ifdef _ENABLE_SHALLOWWATER_NORMAL
            float HCircleRadius = 1;

            // 计算UV
            float2 shallowUV = (input.posWorld.xz - _SWMatParamse.xy) * _SWMatParamse.w + 0.5;
            shallowUV = clamp(shallowUV, 0.0, 1.0);

            float3 shallowNormal = 0;
            shallowNormal.xz = SAMPLE_TEXTURE2D_LOD(_ShallowWaterNormalRT, sampler_LinearClamp, shallowUV, 0).rg * _ShallowIntensity;
            shallowNormal.y = sqrt(1-shallowNormal.x*shallowNormal.x - shallowNormal.z*shallowNormal.z);
            //shallowNormal = normalize(shallowNormal);

            shallowUV = 0.5-abs(shallowUV-0.5);
            float shallowdistance = min(shallowUV.r,shallowUV.y);
            float circle = saturate(HCircleRadius -distance(_TargetPosWS.xz,input.posWorld.xz));
            shallowdistance = saturate(shallowdistance * 4)- saturate(circle*2);

            //shallowNormal.xz = lerp(float2(0,0), shallowNormal.xz, shallowdistance);
		    //normalWS.xz = normalWS.xz + shallowNormal.xz;
            //normalWS = normalize(normalWS);

            normalWS = normalize(normalWS + shallowNormal *shallowdistance);

            float3 mainLightDir = _MainLightPosition.xyz;
            float NdotL = dot(normalWS,mainLightDir);
            color.rgb = NdotL * color;
        #endif 



        return color;
    }
    ENDHLSL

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
            ENDHLSL
        }
    }
}