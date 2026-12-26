Shader "Custom/Environment_TranslucentPlastic"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _BaseMap ("BaseMap", 2D) = "white" {}
        _NormalMap ("NormalMap", 2D) = "bump" {}
        _MaskTex ("MaskMap:0,ao,thickness,0", 2D) = "black" {}

        [Space(20)]
        _Roughness ("Roughness", Range(0.0, 1.0)) = 0.2
        _Metallic ("Metallic", Range(0.0, 1.0)) = 0.1
        _AOIntensity ("AO Intensity", Range(0.0, 1.0)) = 0.0

        [Header(Detail)][Space(10)]
        _DetailNormal ("Detail Normal", 2D) = "bump" {}
        _DetailTiling ("Detail Tiling", Float) = 4.0
        _DetailNormalStrength ("Detail Normal Strength", Range(0,1)) = 0.5

        [Header(ClearCoat)][Space(20)]
        _ClearCoatStrength ("Clear Coat Strength", Range(0,1)) = 0.0
        _ClearCoatSmoothness ("Clear Coat Smoothness", Range(0,1)) = 0.9

        [Header(EnvSpecular)][Space(20)]
        _EnvCube ("Environment Cube", Cube) = "" {}
        _EnvSpecVector ("Env Specular Vector", Vector) = (0, 0, 0, 0)
        _EnvSpecIntensity ("Env Intensity", Float) = 0.0

        [Header(fresnel)][Space(20)]
        _fresnelStrength ("fresnel Strength", Range(0,5)) = 0.0
        _fresnelPower ("fresnel Power", Range(1,8)) = 3.0
        _fresnelColor ("fresnel Color", Color) = (1,1,1,1)

        [Header(MatCap)][Space(20)]
        _MatCapMap("_MatCap 高光",2D) = "black"{}
        _MatCapScale("MatCap 高光强度", Range(0.0, 5.0)) = 1.0

        [Header(thickness)][Space(20)]
        _thicknessStrength ("厚度系数", Range(0,5)) = 1
        _thicknessAlphaADD("厚度透明度添加", Range(0,2)) = 0
        _thicknessColor("厚度颜色", Color) = (0,0,0,0)

        [NoScaleOffset]_RampTexture ("RampTexture", 2D) = "white" {}
        _MaxDepth ("最大深度(反向)", Range(0.001,5)) = 1
        _sssStrength ("sss强度", Range(0,5)) = 1
        _absorptionStrength ("吸收强度", Range(0,5)) = 1
        //_RefractionDistortion ("RefractionDistortion", Range(0,1)) = 0.1

        [Space(20)]
        _LightmapIntensity ("Lightmap Intensity", Range(0, 4)) = 1.0
        _AmbientColor ("AmbientColor", Color) = (0.0, 0.0, 0.0, 1.0)

        [Space(20)]
        [Toggle(_ALPHATEST_ON)] _AlphaClip("AlphaClip", Float) = 0.0
        _Cutoff("Cutoff", Range(0.0, 1.0)) = 0.5

        [Space(20)]
        [Enum(UnityEngine.Rendering.CullMode)] 
        _Cull("Cull Mode", Float) = 2.0

    }

    SubShader
    {

        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Environment_Water"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            Blend SrcAlpha OneMinusSrcAlpha 
            ZWrite Off
            ZTest LEqual
            Cull[_Cull]

            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GlobalIllumination.hlsl"

            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile_fog

            TEXTURE2D(_BaseMap);                SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);              SAMPLER(sampler_NormalMap);
            TEXTURE2D(_MaskTex);                SAMPLER(sampler_MaskTex);
            TEXTURE2D(_DetailNormal);           SAMPLER(sampler_DetailNormal);
                                                
            TEXTURECUBE(_EnvCube);              SAMPLER(sampler_EnvCube);
            TEXTURE2D(_MatCapMap);              SAMPLER(sampler_MatCapMap);
			TEXTURE2D(_RampTexture);            SAMPLER(sampler_RampTexture);
                            
            TEXTURE2D(_CameraOpaqueTexture);    SAMPLER(sampler_CameraOpaqueTexture);
            TEXTURE2D(_CameraDepthTexture);     SAMPLER(sampler_CameraDepthTexture);
            SAMPLER(samplerunity_LightmapInd);
            
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _NormalMap_ST;
                half4 _BaseColor;

                half _Roughness;
                half _Metallic;
                half _AOIntensity;

                half _DetailTiling;
                half _DetailNormalStrength;

                half _ClearCoatStrength;
                half _ClearCoatSmoothness;

                float4 _EnvSpecVector;
                half _EnvSpecIntensity;

                half  _fresnelStrength;
                half  _fresnelPower;
                half4 _fresnelColor;

                half _MatCapScale;

                half _LightmapIntensity;
                half4 _AmbientColor;

                half _thicknessStrength;
                half _thicknessAlphaADD;
                half3 _thicknessColor;

                half _MaxDepth;
                half _sssStrength;
                half _absorptionStrength;
                //half _RefractionDistortion;

                half _Cutoff;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
            };

            struct Varyings
            {
                float4 positionCS       : SV_POSITION;
                float2 uv               : TEXCOORD0;
                float3 normalWS         : TEXCOORD1;
                float3 viewDirWS        : TEXCOORD2;
                float3 posWS            : TEXCOORD3;
                float4 tangentWS        : TEXCOORD4;
                float4 posSS            : TEXCOORD5;
                float3 refractionDir    : TEXCOORD6;
                float2 lightmapUV       : TEXCOORD7;

                float fogFactor         : TEXCOORD8;
            };

            Varyings vert (Attributes v)
            {
                Varyings o;

                o.uv = v.uv;

                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.posSS = ComputeScreenPos(o.positionCS);
                o.viewDirWS = GetWorldSpaceViewDir(o.posWS);

                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w);
                o.refractionDir = normalize(refract(o.viewDirWS, o.normalWS, 0.5));

                o.lightmapUV = v.uv2 * unity_LightmapST.xy + unity_LightmapST.zw;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);


                return o;
            }

            float3 GetNormal(Varyings i, float detailTiling, float detailNormalStrength)
            {

                float2 normalUV = i.uv.xy * _NormalMap_ST.xy + _NormalMap_ST.zw;
                float3 baseNormalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, normalUV));
                float2 detailUV = i.uv * detailTiling;

                float3 detailNormalTS = UnpackNormal( SAMPLE_TEXTURE2D(_DetailNormal, sampler_DetailNormal, detailUV) );

                float3 flatDetail = float3(0.0, 0.0, 1.0);
                detailNormalTS = lerp(flatDetail, detailNormalTS, detailNormalStrength);

                // 合并
                float3 normalTS = normalize(float3( baseNormalTS.xy + detailNormalTS.xy, baseNormalTS.z * detailNormalTS.z));

                float3 N = normalize(i.normalWS);
                float3 T = normalize(i.tangentWS.xyz);
                float3 B = cross(N, T) * i.tangentWS.w;

                float3x3 TBN = float3x3(T, B, N);
                return normalize(mul(normalTS, TBN));
            }

            float3 DepthToPosWS(float2 screenUV)
			{
				//只支持透视相机
				// float sceneDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_CameraDepthTexture, screenUV);
				// sceneDepth = LinearEyeDepth(sceneDepth, _ZBufferParams);
				// float3 sceneViewDirWS = sceneDepth / viewDirWS.w * viewDirWS.xyz; //sceneViewDirWS/viewDirWS = sceneDepth / waterDepth,相似三角形
				// float3 scenePosWS = _WorldSpaceCameraPos + sceneViewDirWS;
				// return scenePosWS;

				float deviceDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_CameraDepthTexture, screenUV);
				#if UNITY_REVERSED_Z
					deviceDepth = deviceDepth;
				#else
					deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1, deviceDepth);
				#endif
				float3 positionWS = ComputeWorldSpacePosition(screenUV, deviceDepth, UNITY_MATRIX_I_VP);
				return positionWS;
			}	

            void AccumulateLight(Light light, float3 normalWS, float3 viewDir, float3 albedo, float roughness,
                float metallic, float clearCoatStrength, float clearCoatSmoothness, 
                out float3 diffuseOut, out float3 specOut, out float3 coatOut )
            {
                float3 lightDir = normalize(light.direction);
                float attenuation = light.distanceAttenuation * light.shadowAttenuation;
                float3 lightColor = light.color * attenuation;
            
                float NdotL = saturate(dot(normalWS, lightDir));
                float diffuse = saturate(NdotL);
            
                float3 halfDir = normalize(lightDir + viewDir);
                float NdotH = saturate(dot(normalWS, halfDir));
                
                float shininess = lerp(8.0, 256.0, 1.0 - roughness);
                float spec = pow(NdotH, shininess) * 0.5;
            
                float3 specColor = lerp(float3(1,1,1), albedo, metallic);
            
                float3 halfDirCoat = normalize(lightDir + viewDir);
                float NdotH_coat = saturate(dot(normalWS, halfDirCoat));
            
                float coatShininess = lerp(64.0, 512.0, clearCoatSmoothness);
                float coatSpec = pow(NdotH_coat, coatShininess);
                coatSpec = smoothstep(0.0, 1.0, coatSpec);
            
                diffuseOut = albedo * diffuse * lightColor;
                specOut = spec * specColor * lightColor;
                coatOut = coatSpec * clearCoatStrength * lightColor;
            }


            half4 frag (Varyings i) : SV_Target
            {
                float4 shadowCoord = TransformWorldToShadowCoord(i.posWS);
                float2 albedoUV = i.uv.xy * _BaseMap_ST.xy + _BaseMap_ST.zw;
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, albedoUV) * _BaseColor;
                float4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, i.uv);
                half emission = 1.0;    //mask.g;
                half ao = lerp(1.0, mask.g, _AOIntensity);
                albedo.rgb *= ao;

                half thicknessRe = saturate(1 - mask.r);
                thicknessRe *= thicknessRe * _thicknessStrength;
                half thickness = saturate(1 - thicknessRe);

                albedo.rgb = lerp(_thicknessColor, albedo.rgb, thickness);

                float3 normalWS = GetNormal(i, _DetailTiling, _DetailNormalStrength);
                float3 viewDir = normalize(i.viewDirWS);
                float3 reflectDir = reflect(-viewDir, normalWS);

                AlphaDiscard(albedo.a , _Cutoff);

                // 简单近似：插值反射方向
                float3 blurDir = normalize(lerp(normalize(reflectDir + _EnvSpecVector.rgb), normalWS, _Roughness * 0.7));

                float3 totalDiffuse = 0;
                float3 totalSpec = 0;
                float3 totalCoat = 0;

                // ===== 主光 =====
                Light mainLight = GetMainLight(shadowCoord);
                float3 lightDir = mainLight.direction;

                float NdotL = dot(normalWS, lightDir);
                half NoV = saturate(dot(viewDir, normalWS));
                half HNoL = NdotL * 0.5 + 0.5;

                half3 bakedGI = _AmbientColor.rgb;
                
                // Env Specular
                half3 envColor = SAMPLE_TEXTURECUBE(_EnvCube, sampler_EnvCube, blurDir).rgb;
                float fresnelEnv = pow((1.0 - NoV), 4.0);
                half envSpec = (1.0 - _Roughness) * 0.8;

                bakedGI += SampleSH(normalWS);

                float3 d, s, c;
                AccumulateLight(mainLight, normalWS, viewDir, albedo.rgb, _Roughness,
                    _Metallic, _ClearCoatStrength, _ClearCoatSmoothness,
                    d, s, c );

                totalDiffuse += d;
                totalSpec += s;
                totalCoat += c;

                // ===== 额外光源 =====
                #ifdef _ADDITIONAL_LIGHTS
                        uint lightCount = GetAdditionalLightsCount();

                        for (uint x = 0; x < lightCount; x++)
                        {
                            Light light = GetAdditionalLight(x, i.posWS);

                            float3 d2, s2, c2;
                            AccumulateLight(light, normalWS, viewDir, albedo.rgb, _Roughness,
                                _Metallic, _ClearCoatStrength, _ClearCoatSmoothness,
                                d2, s2, c2 );

                            totalDiffuse += d2;
                            totalSpec += s2;
                            totalCoat += c2;
                        }
                #endif

                half3 color = totalDiffuse + totalSpec + totalCoat;

                // // Specular（塑料）+ bakedDiffuse
                float3 halfDir = normalize(lightDir + viewDir);
                float NdotH = saturate(dot(normalWS, halfDir));

                half shininess = lerp(8.0, 128.0, 1.0 - _Roughness);
                half spec = pow(NdotH, shininess) * 0.5;

                half3 envSpecular = envColor * (fresnelEnv + spec) * envSpec * _EnvSpecIntensity;
                half3 bakedDiffuse = bakedGI * albedo.rgb * _LightmapIntensity * ao;

                color += envSpecular + bakedDiffuse;

                // 厚度感 (菲涅尔边缘染色) 
                float fresnelMask = 1 - pow(1 - NoV, _fresnelPower) * _fresnelStrength;
                fresnelMask = saturate(fresnelMask);

                color = lerp(_fresnelColor.rgb, color, fresnelMask);

                // SSS + absorption
                float3 posWS = i.posWS;
                float2 screenUV = i.posSS.xy / i.posSS.w;
                float3 scenePosWS = DepthToPosWS(screenUV);
                float Dis = length(scenePosWS - posWS);
                Dis *= _MaxDepth;

                half rampUVu = min(Dis, thickness);
                half4 absorptionColor = SAMPLE_TEXTURE2D(_RampTexture, sampler_RampTexture, float2(rampUVu, 0.25));
                half3 scatterColor = SAMPLE_TEXTURE2D(_RampTexture, sampler_RampTexture, float2(rampUVu, 0.75)).rgb;
                scatterColor *=  HNoL * _sssStrength * mainLight.shadowAttenuation;
                absorptionColor.a = saturate(absorptionColor.a * _absorptionStrength);

                color = lerp(color, absorptionColor.rgb, absorptionColor.a);
                color += scatterColor;

                // 折射
                //float3 refractionDir = refract(viewDir, normalWS, 1);           // IOR_Ratio = n1/n2 (空气1.0/玻璃1.5)
                //float2 distortionOffset = i.refractionDir.xy * _RefractionDistortion * 0.1;
                //float2 refractionUV = screenUV - distortionOffset;
                //half3 sceneColor = SAMPLE_TEXTURE2D(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, refractionUV).rgb;

                // matCap
                float3 normalVS = TransformWorldToViewNormal(normalWS);
                half2 matCapUV = normalVS.xy * 0.5 + 0.5; 
                half3 matCapCol = SAMPLE_TEXTURE2D(_MatCapMap, sampler_MatCapMap, matCapUV).rgb;
                matCapCol *= HNoL * _MatCapScale * mainLight.shadowAttenuation;

                color += matCapCol;

                // fog
                float fogFactor = smoothstep(0.0, 1.0, i.fogFactor);
                color = MixFog(color, fogFactor);

                float alpha = saturate(albedo.a + thicknessRe * _thicknessAlphaADD);

                //color = absorptionColor.rgb;

                return half4(color, alpha);
            }

            ENDHLSL
        }


        //Pass
        //{
        //    Name "ShadowCaster"
        //    Tags
        //    {
        //        "LightMode" = "ShadowCaster"
        //    }
 
        //    // -------------------------------------
        //    // Render State Commands
        //    ZWrite On
        //    ZTest LEqual
        //    ColorMask 0
        //    Cull[_Cull]
 
        //    HLSLPROGRAM
        //    #pragma target 2.0
 
        //    // -------------------------------------
        //    // Shader Stages
        //    #pragma vertex ShadowPassVertex
        //    #pragma fragment ShadowPassFragment

        //    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            
        //    // -------------------------------------
        //    // Includes
        //    // #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
        //    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
        //    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
        //    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
        //    #if defined(LOD_FADE_CROSSFADE)
        //    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        //    #endif
        //    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 
        //    // Shadow Casting Light geometric parameters. These variables are used when applying the shadow Normal Bias and are set by UnityEngine.Rendering.Universal.ShadowUtils.SetupShadowCasterConstantBuffer in com.unity.render-pipelines.universal/Runtime/ShadowUtils.cs
        //    // For Directional lights, _LightDirection is used when applying shadow Normal Bias.
        //    // For Spot lights and Point lights, _LightPosition is used to compute the actual light direction because it is different at each shadow caster geometry vertex.
        //    float3 _LightDirection;
        //    float3 _LightPosition;
 
        //    CBUFFER_START(UnityPerMaterial)
        //        float4 _BaseMap_ST;
        //        float4 _NormalMap_ST;
        //        half4 _BaseColor;
        //        half4 _EmissionColor;
        //        half _EmissionIntensity;
        //        half4 _AmbientColor;

        //        half _Roughness;
        //        half _Metallic;

        //        float _DetailTiling;
        //        half _DetailNormalStrength;

        //        half _ClearCoatStrength;
        //        half _ClearCoatSmoothness;

        //        half _RimStrength;
        //        half _RimPower;
        //        half4 _RimColor;

        //        float4 _EnvSpecVector;
        //        half _EnvSpecIntensity;

        //        half _LightmapIntensity;

        //        // AlphaClip
        //        half _Cutoff;
        //    CBUFFER_END
 
        //    struct Attributes
        //    {
        //        float4 positionOS   : POSITION;
        //        float3 normalOS     : NORMAL;
        //        float2 texcoord0    : TEXCOORD0;
        //        float2 texcoord1    : TEXCOORD1;
        //        float4 color        : COLOR;
        //        UNITY_VERTEX_INPUT_INSTANCE_ID
        //    };
 
        //    struct Varyings
        //    {
        //        float2 uv            : TEXCOORD0;
        //        float4 positionHCS   : SV_POSITION;
        //        float3 positionWS    : TEXCOORD1;
        //        UNITY_VERTEX_INPUT_INSTANCE_ID
        //    };
 
        //    float4 GetShadowPositionHClip(Attributes i)
        //    {
        //        float3 positionWS = TransformObjectToWorld(i.positionOS.xyz);
        //        float3 normalWS = TransformObjectToWorldNormal(i.normalOS);
 
        //        float3 lightDirectionWS = _LightDirection;

        //        float4 positionHCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
 
        //        #if UNITY_REVERSED_Z
        //            positionHCS.z = min(positionHCS.z, UNITY_NEAR_CLIP_VALUE);
        //        #else
        //            positionHCS.z = max(positionHCS.z, UNITY_NEAR_CLIP_VALUE);
        //        #endif
 
        //        return positionHCS;
        //    }
 
        //    Varyings ShadowPassVertex(Attributes v)
        //    {
        //        Varyings o;
        //        UNITY_SETUP_INSTANCE_ID(v);
        //        UNITY_TRANSFER_INSTANCE_ID(v, o);
 
        //        float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
        //        v.positionOS.xyz = TransformWorldToObject(positionWS);
 
        //        o.uv = TRANSFORM_TEX(v.texcoord0, _BaseMap);
        //        o.positionHCS = GetShadowPositionHClip(v);
        //        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        //        return o;
        //    }
 
        //    half4 ShadowPassFragment(Varyings i) : SV_TARGET
        //    {
        //        UNITY_SETUP_INSTANCE_ID(i);
        //        Alpha(SampleAlbedoAlpha(i.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap)).a, _BaseColor, _Cutoff);

        //        return 0;
        //    }
        //    ENDHLSL
        //}

    }
    //CustomEditor "EnvironmentGUI"
}