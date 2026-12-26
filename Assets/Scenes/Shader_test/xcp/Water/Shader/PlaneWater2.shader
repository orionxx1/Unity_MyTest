Shader "Custom/Water"
{
    Properties
    {
        _Color1 ("WaterColor Shallow", Color) = (0,0.15,0.115,1)
        _Color2 ("WaterColor Deep", Color) = (0,0.15,0.115,1)
        _ColorOffset ("ColorOffset",Range(-1,1)) = 0.0
        _ColorInfluence ("ColorInfluence",Range(0,1)) = 0.0
        _DiffZScale ("Diff Z Scale(Rev)",Range(0.001,10)) = 1.0

        [Header(Refraction)]
        _Distortion ("折射扭曲", Range(0,5)) = 0.5

        [Space(30)]
        [Header(Wave normal Maps)]
        _WaveMapL ("Wave Map Large", 2D) = "bump" {}
        _WaveMapIntensity("法线强度", Range(0,2)) = 1
        _Fadeout("渐隐", Range(0,20)) = 2.8

        [Space(30)]
        [Header(Reflection)]
        [Toggle(_USE_STATIC_CUBEMAP)]_USE_STATIC_CUBEMAP("静态cubemap", Float) = 0
        _ReflectCube("Reflection Cubemap", Cube) = "_Skybox"{}
        _NoiseScale ("NoiseScale", Range(0,0.5)) = 0.1
        _ReflectionAlpha("ReflectionAlpha", Range(0,1)) = 1.0

        [Space(30)]
        [Header(Foam)]
        _FoamTex("FoamTex", 2D) = "blanck" {}
        _FoamColor("FoamColor", Color) = (1,1,1,1)
        _FoamDistance("FoamDistance(Rev)", Range(0.001, 10)) = 1
        _FoamSmooth("FoamSmooth", Range(0.01, 1)) = 0.1
        _FoamSmoothL("FoamSmooth", Range(0.01, 1)) = 0.1
        _FoamSmoothH("FoamSmooth", Range(0.01, 1)) = 0.1
        _FoamStrength("FoamStrength", Range(0.1, 20)) = 1

        [Space(30)]
        [Header(Caustic)]
        _CausticColor("FoamColor", Color) = (1,1,1,1)
        _CausticTex ("CausticTex (T:size O:Speed)", 2D) = "white" {}
        _CausticDiffZ ("Caustic Area", Range(0.001,2)) = 0.5
        _CausticStrength ("CausticStrength", Range(0,50)) = 1.0

        [Space(30)]
        [Header(Spec)]
        _SpecPower("SpecPower", Range(1, 500)) = 10
        _SpecStrength("SpecStrength", Range(0.01, 20.0)) = 1.0
    }

    SubShader
    {
        Tags {"RenderType" = "Transparent"  "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline"}
        
        ZWrite off
        // Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE

		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color1;
            half4 _Color2;
            half _ColorOffset;
            half _ColorInfluence;
            half _DiffZScale;

            half _Distortion;

            half4 _WaveMapL_ST;
            half _WaveMapIntensity;
            half _Fadeout;

            samplerCUBE _ReflectCube;
            half _NoiseScale;
            half _ReflectionAlpha;

            float4 _FoamTex_ST;
            half4 _FoamColor;
            half _FoamDistance;
            half _FoamSmooth;
            half _FoamSmoothL;
            half _FoamSmoothH;
            half _FoamStrength;
        
            half4 _CausticColor;
            float4 _CausticTex_ST;
            half _CausticDiffZ;
            half _CausticStrength;

            half _SpecPower;
            half _SpecStrength;

        CBUFFER_END

        TEXTURE2D(_WaveMapL);
        TEXTURE2D(_FoamTex);
        TEXTURE2D(_CausticTex);
        TEXTURECUBE(_SkyCube);

        SAMPLER(sampler_WaveMapL);
        SAMPLER(sampler_FoamTex);
        SAMPLER(sampler_CausticTex);
        SAMPLER(sampler_SkyCube);

        struct a2v
        {
            float4 vertex   :POSITION;
            float3 normal   :NORMAL;
            float4 tangent  :TANGENT;
            float4 color    :COLOR;
            float2 uv       :TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct v2f
        {
            float4 positionHCS  :SV_POSITION;
            float3 positionWS   :TEXCOORD0;
            float3 normalWS     :TEXCOORD1;
            float3 tangentWS    :TEXCOORD2;
            float3 biTangentWS  :TEXCOORD3;
            float4 positionSS   :TEXCOORD4;
            float2 uv           :TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
			UNITY_VERTEX_OUTPUT_STEREO
        };

        //过渡计算
        float ComputeDistanceFade(float length,float coefficient){
            return exp( -coefficient*length);
        }

        float ApproximateFresnel(float F0, float NdotV)
        {
            return F0 + (1 - F0) * exp2((-5.55473 * NdotV - 6.98316 ) * NdotV);
        }

        ENDHLSL

        
        Pass
        {
            Name "PlaneWaterShading"
            Tags {"LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma prefer_hlslcc gles

            #pragma shader_feature_local _USE_STATIC_CUBEMAP

            // Universal Pipeline keywords
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE

            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #pragma vertex vert
            #pragma fragment frag

            v2f vert(a2v v)
            {
				v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
				
				o.positionHCS = TransformObjectToHClip(v.vertex);
                o.positionSS = ComputeScreenPos(o.positionHCS);
                o.positionWS = TransformObjectToWorld(v.vertex);

                o.normalWS = TransformObjectToWorldNormal(v.normal);
                o.tangentWS = TransformObjectToWorldDir(v.tangent.xyz);
                o.biTangentWS = cross(o.normalWS,o.tangentWS) * v.tangent.w * GetOddNegativeScale();
 
                o.uv = v.uv;
                return o;
            }


            half4 frag(v2f i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                
                float2 uv = i.uv;

                float3 normalWS = i.normalWS;
                float3 posWS = i.positionWS;
                float3 viewDirWS = GetCameraPositionWS() - posWS;
                float camDistance = length(viewDirWS);
                viewDirWS = normalize(viewDirWS);
                float2 posWSxz = posWS.xz;
                half2 screenUV = (i.positionSS).xy / (i.positionSS).w;

                Light mainLight = GetMainLight();
                float3 lightDirWS = normalize(mainLight.direction);
                
                float NdotV = saturate(dot(normalWS, viewDirWS));
                half3 halfDir = normalize(viewDirWS + lightDirWS);
                
                // Fresnel
                half _F0 = 0.2;
                float F = ApproximateFresnel(_F0, NdotV);
                
                // 深度
                float rawDepth = SampleSceneDepth(screenUV.xy).x;
                #if !UNITY_REVERSED_Z
                    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1, rawDepth);
                #endif

                // 深度差
                float3 samplePosWS = ComputeWorldSpacePosition(i.positionHCS.xy / _ScaledScreenParams.xy, rawDepth, UNITY_MATRIX_I_VP);
                float positionDiff = length(samplePosWS - posWS);
                float diffZ = saturate(positionDiff * _DiffZScale);
                
                // Normal Map
                half distanceBlend = pow(F, _Fadeout * saturate(1 - (camDistance) * 0.006));
                
                half2 waveNormalTSUV = uv * _WaveMapL_ST.xy + frac(_Time.y * _WaveMapL_ST.zw);
                half3 waveNormalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_WaveMapL, sampler_WaveMapL, waveNormalTSUV), _WaveMapIntensity);
                waveNormalTS.z = sqrt(1 - saturate(dot(waveNormalTS.xy,waveNormalTS.xy)));

                float3x3 TBN = float3x3(i.tangentWS, i.biTangentWS, i.normalWS);
                float3 waveNormalWS = TransformTangentToWorld(waveNormalTS,TBN);
                waveNormalWS = normalize(waveNormalWS);
                waveNormalWS = lerp(waveNormalWS, normalWS, distanceBlend);

                // Reflect
                half3 reflectNoise = waveNormalWS.xyz * _NoiseScale;
                half3 reflDir = reflect(-viewDirWS, normalWS);
            #if _USE_STATIC_CUBEMAP
                half3 reflectColor = texCUBE(_ReflectCube, reflDir + reflectNoise);
            #else
                half3 reflectColor = SAMPLE_TEXTURECUBE_LOD(_SkyCube, sampler_SkyCube, reflDir + reflectNoise, 0.0f);//texCUBE(_SkyCube, reflDir + reflectNoise);
            #endif 
                
                // Refract
                float2 offset = waveNormalTS.xy * _Distortion;
                half2 refractUV = i.positionSS.xy + saturate(diffZ - 0.3) * offset;
                half3 refractColor = SampleSceneColor(refractUV / i.positionSS.w);

                // Foam
                half2 foamDetailNoiseUV = uv * _FoamTex_ST.xy + frac(_FoamTex_ST.zw * _Time.x);
                half foamDetailNoise = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, foamDetailNoiseUV).r;
                half foamMask = saturate( positionDiff * _FoamDistance);
                half foamDetail  = smoothstep(foamMask, foamMask + _FoamSmooth, foamDetailNoise) ;
                half foamDetail2 = smoothstep(_FoamSmoothL, _FoamSmoothH, foamDetailNoise) * foamMask;

                half3 foamColor = (foamDetail + foamDetail2) * _FoamStrength * _FoamColor;

                half2 foamDetailNoiseUV2 = uv * _FoamTex_ST.xy + frac(_FoamTex_ST.zw * _Time.x);


                //Caustic
                half2 causticUV = uv;
                half3 causticTex  = SAMPLE_TEXTURE2D(_CausticTex, sampler_CausticTex, causticUV * _CausticTex_ST.xx + frac(_Time.y * _CausticTex_ST.zw * -0.5));
                half3 causticTex2 = SAMPLE_TEXTURE2D(_CausticTex, sampler_CausticTex ,causticUV * _CausticTex_ST.yy + frac(_Time.y * _CausticTex_ST.zw));

                half causticDiffZ = saturate(positionDiff * _CausticDiffZ);
                half normaly = i.normalWS.y;
                half causticMask = causticDiffZ * normaly * _CausticStrength;
                half3 causticColor = min(causticTex, causticTex2) * causticMask  * _CausticColor;

                // Specular
                half3 blinnphongSpec = pow(saturate(dot(waveNormalWS, halfDir)), _SpecPower);
                blinnphongSpec *= mainLight.color * _SpecStrength;
                
                // WaterColor
                half3 waterColor = lerp(_Color1, _Color2, saturate(diffZ + _ColorOffset));
                waterColor = lerp(waterColor, reflectColor, F * _ReflectionAlpha);
                waterColor = lerp(refractColor, waterColor, _ColorInfluence * diffZ);
                
                waterColor += blinnphongSpec + foamColor + causticColor;

                
                return half4(waterColor, 1);
            }



            ENDHLSL
        }
        
    }
    
    FallBack "Hidden/InternalErrorShader"
}

