Shader "Custom/Hologram"
{
    Properties
    {
        _MinHeight ("Min Height", Float) = 0
        _MaxHeight ("Max Height", Float) = 10
        _BottomColor ("Bottom Color", Color) = (0,0,0.5,1)
        _TopColor ("Top Color", Color) = (0,1,1,1)
        _WireFrame_BottomColor ("WireFrame Bottom Color", Color) = (0,0,0.5,1)
        _WireFrame_TopColor ("WireFrame Top Color", Color) = (0,1,1,1)
        _WireFrameIntensity ("WireFrame Intensity", Range(0,20)) = 1
        [NoScaleOffset]_WireFrame ("WireFrameTex", 2D) = "black" {}  
        _Transparency ("Transparency", Range(0,1)) = 0.5
        [HDR]_Outline_BottomColor ("Outline Bottom Color", Color) = (1,1,1,1)
        [HDR]_Outline_TopColor ("Outline Top Color", Color) = (1,1,1,0.5)
        _OutlineWidth("Outline Width", Range(0,1)) = 0.1

        [Toggle(_ENABLEJITTER)]_EableJitter("EnableJitter", Float) = 1
        _JitterTime("JitterTime", Float) = 0.5
        _JitterSpaceTime("JitterSpaceTime", Float) = 3
        _JitterOffset("JitterOffset", Range(0,1)) = 0.05
        _JitterYScale("JitterYScale", Float) = 1
        _JitterSpeed("_JitterSpeed", Float) = 30
        _JitterColor("JitterColor", Color) = (1,1,1,1)
        _JitterColorIntensity("JitterColorIntensity", Range(0,5)) = 2

        [Toggle(_ENABLESCANLINE)]_EableScanLine("EnableScanLine", Float) = 1
        [NoScaleOffset]_ScanLineTex ("ScanLineTex", 2D) = "black" {} 
        _LineSpeed ("LineSpeed", Float) = -0.4
        _LineFrequency ("LineFrequency", Float) = 0.11
        _LineOffset("LineOffset", float) = 0.0
        _LineColor("LineColor", Color) = (0,0.5,1,1)
        _LineIntensity("LineIntensity", Range(0,5)) = 3.6

        // [HDR]_FresnelColor ("Fresnel Color", Color) = (0,0.5,1,1)
        // _FresnelPower ("Fresnel Power", Range(0,10)) = 2
        // _FresnelIntensity ("Fresnel Intensity", Range(0,1)) = 1

        [KeywordEnum(NoDebug, LocalPosY)] _DebugMode ("Debug Mode", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" }
        

        HLSLINCLUDE
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _MinHeight;
                float _MaxHeight;
                half4 _BottomColor;
                half4 _TopColor;
                half4 _WireFrame_BottomColor;
                half4 _WireFrame_TopColor;
                half _WireFrameIntensity;
                half _Transparency;
                half4 _Outline_BottomColor;
                half4 _Outline_TopColor;
                float _OutlineWidth;

                float _JitterTime;
                float _JitterSpaceTime;
                float _JitterOffset;
                float _JitterYScale;
                float _JitterSpeed;
                half4 _JitterColor;
                half _JitterColorIntensity;

                float _LineSpeed;
                float _LineFrequency;
                float _LineOffset;
                half4 _LineColor;
                half _LineIntensity;

                // half4 _FresnelColor;
                // half _FresnelPower;
                // half _FresnelIntensity;
            CBUFFER_END

			TEXTURE2D(_WireFrame);
			SAMPLER(sampler_WireFrame);

			TEXTURE2D(_ScanLineTex);
			SAMPLER(sampler_ScanLineTex);

            float GetTimeToJitter()
            {
                //float optTime = saturate(5.0 * max(0.0, _Time.y % (_JitterSpaceTime + _JitterTime) - _JitterSpaceTime)/ _JitterTime);
                float optTime = saturate(5.0 * max(0.0,fmod(_Time.y, _JitterSpaceTime + _JitterTime)  - _JitterSpaceTime)/ _JitterTime);
                //float optTime = max(0.0, _Time.y % (_JitterSpaceTime + _JitterTime) - _JitterSpaceTime);
                return optTime;
            }

            float3 VertexJitterOffset(float3 vertex)
            {
                #if defined(_ENABLEJITTER)
                    float timeToJitter = GetTimeToJitter();
                    //float jitterPosY = vertex.y + _SinTime.y + 1;
                    // float jitterPosY = sin(vertex.y * 2  + 1);
                    float jitterPosY = sin(vertex.y * _JitterYScale + _Time.w* _JitterSpeed );
                    float offset = jitterPosY * _JitterOffset * timeToJitter;
                    return float3(offset,0,offset);
                #else
                    return 0;
                #endif
            }
		ENDHLSL

        Pass
        {
            Tags
            {
                "LightMode" = "SRPDefaultUnlit"
            }
            Name "Depth PrePass"
            ZWrite On
            Cull Back 
			ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            #pragma shader_feature _ENABLEJITTER

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                v.positionOS.xyz = v.positionOS.xyz + VertexJitterOffset(v.positionOS.xyz);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Name "Outline"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull front 

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
   
            #pragma shader_feature _ENABLEJITTER

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float localPosY : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                v.positionOS.xyz = v.positionOS.xyz + VertexJitterOffset(v.positionOS.xyz);
                float aspect = abs(UNITY_MATRIX_P[1][1]/UNITY_MATRIX_P[0][0]);
                float4 positionCS =  TransformObjectToHClip(v.positionOS.xyz);
                float3 viewNormal = mul((float3x3)UNITY_MATRIX_IT_MV, v.normalOS.xyz);   
                viewNormal.z = -0.5;
                viewNormal = normalize(viewNormal);
                float3 norMmalCS = normalize(mul((float3x3)UNITY_MATRIX_P,viewNormal));
                norMmalCS.x /=aspect;

                positionCS.xy += norMmalCS.xy * 0.05 *_OutlineWidth * positionCS.w;
                o.positionCS = positionCS;
                o.localPosY = v.positionOS.y;
                //o.positionCS = TransformObjectToHClip(v.positionOS.xyz);     

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float heightRange = max(0.001, _MaxHeight - _MinHeight);
                float heightFactor = saturate((i.localPosY - _MinHeight) / heightRange);  
                half4 color = lerp(_Outline_BottomColor, _Outline_TopColor, heightFactor);
                color.a = color.a * _Transparency;
                return color;
            }
            ENDHLSL
        }


        Pass
        {
            Tags
            {
                "LightMode" = "UniversalForwardOnly"
            }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back 

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
   
            #pragma shader_feature _DEBUGMODE_NODEBUG _DEBUGMODE_LOCALPOSY
            #pragma shader_feature _ENABLEJITTER
            #pragma shader_feature _ENABLESCANLINE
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
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                float localPosY : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                v.positionOS.xyz = v.positionOS.xyz + VertexJitterOffset(v.positionOS.xyz);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;             
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);              
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.viewDirWS = GetWorldSpaceViewDir(positionWS);            
                //o.localPosY = positionWS.y;;
                o.localPosY = v.positionOS.y;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 normalWS = normalize(i.normalWS);
                float3 viewDirWS = normalize(i.viewDirWS);

                float heightRange = max(0.001, _MaxHeight - _MinHeight);
                float heightFactor = saturate((i.localPosY - _MinHeight) / heightRange);  
                half4 baseColor = lerp(_BottomColor, _TopColor, heightFactor);
                half4 wireFrameColor = lerp(_WireFrame_BottomColor, _WireFrame_TopColor, heightFactor);

                // float timeToJitter = GetTimeToJitter();
                // float fresnel = pow(1 - saturate(dot(normalWS, viewDirWS)), _FresnelPower);
                // half3 fresnelColor = _FresnelColor.rgb * fresnel * _FresnelIntensity * timeToJitter;
                float jitter = saturate(VertexJitterOffset(float3(0 , 0, 0)).x);
                half3 jitterColor = _JitterColor.rgb * jitter * _JitterColorIntensity;

                half wireFrame = SAMPLE_TEXTURE2D(_WireFrame, sampler_WireFrame, i.uv).r;
                wireFrame = saturate(wireFrame * _WireFrameIntensity);

                #if defined(_ENABLESCANLINE)
                    float2 lineUV = float2(0.0, frac(i.localPosY * _LineFrequency + _Time.y * _LineSpeed + _LineOffset));
                    //float2 lineUV = float2(frac(i.localPosY * _LineFrequency + _Time.y * _LineSpeed), 0);
                    half lineMask = SAMPLE_TEXTURE2D(_ScanLineTex, sampler_ScanLineTex, lineUV).r * _LineIntensity;
                    half3 lineColor = _LineColor.rgb * lineMask;
                #else
                    half lineMask = 0;
                    half3 lineColor = 0;
                #endif

                half3 finalRGB =  lerp(baseColor.rgb,  wireFrameColor.rgb * (1.0 + lineMask) , wireFrame) + jitterColor + lineColor;
                half alpha = lerp(baseColor.a, saturate(wireFrameColor.a + lineMask) , wireFrame);
                alpha = lerp(alpha, alpha * _JitterColorIntensity, jitter) * _Transparency;

                //return half4(jitterColor, 1);
				#if defined(_DEBUGMODE_LOCALPOSY)
					return half4(heightFactor.xxx, 1);
				#endif
                return half4(finalRGB, alpha);
            }
            ENDHLSL
        }
    }
}
