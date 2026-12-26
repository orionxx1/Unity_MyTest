#ifndef MobileSSPRInclude
#define MobileSSPRInclude

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_SSPR_ColorRT);
sampler LinearClampSampler;


half4 GetResultReflection(float4 screenPos, float2 screenSpaceNoise) 
{ 
    half4 SSPRResult = 0;
#if _SSPR    
    half2 screenUV = screenPos.xy / screenPos.w;
    SSPRResult = SAMPLE_TEXTURE2D(_SSPR_ColorRT, LinearClampSampler, screenUV + screenSpaceNoise); // 使用LinearClampSampler使其模糊
#endif

    return SSPRResult;
}

half3 GetGlossyEnvironmentReflection(float3 posWS, half roughness)
{
    half3 viewWS = (posWS - _WorldSpaceCameraPos);
    viewWS = normalize(viewWS);

    half3 reflectDirWS = viewWS * half3(1,-1,1);    // 在水平面上反射

    // 采样环境
    half3 reflectionProbeResult = GlossyEnvironmentReflection(reflectDirWS, roughness, 1);  

    return reflectionProbeResult;
}

void SSPR(inout half3 reflectionColor, inout half ssprIntensity, float2 screenUV)
    {
    #if defined(_MobileSSPR)  
        half4 ssprColor = SAMPLE_TEXTURE2D(_SSPR_ColorRT, sampler_LinearClamp, screenUV);
        reflectionColor = lerp(reflectionColor, ssprColor.rgb, ssprColor.a);
        ssprIntensity = ssprIntensity * ssprColor.a;
    #else
        ssprIntensity = 0.0;
    #endif
}

#endif
