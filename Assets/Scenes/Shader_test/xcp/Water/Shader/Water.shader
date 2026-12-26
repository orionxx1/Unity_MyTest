Shader "Custom/Water"
{
	Properties 
	{
		[Header(Wave)]
		[Toggle(_ENABLEWAVE)]_EnableWave("EnableWave", Float) = 0
		_WaveStrength("WaveStrength", Range(0, 1)) = 1

		[Header(NormalMap)]
		[NoScaleOffset]_NormalMap ("Normal Map", 2D) = "white" {}
		_NormalMapScale ("NormalMapScale", Float) = 10
		_NormalMapDistort ("NormalMapDistort", Range(0, 2)) = 0.5
		_BumpScale ("Bump Scale", Range(0, 2)) = 1
		_FlowSpeed ("Flow Speed", Float) = 2
		_FlowDirection("FlowDir(xy:BigWave,zw:SmallWave)", Vector) = (-1, -0.2, 1, 1)

		[Header(Water Color)]
		_MaxDepth ("MaxVisibilityDepth", Float) = 5
		_SideMaxDepth ("SideMaxDepth", Float) = 10
		_EdgeWidth("EdgeWidth", Float) = 0.5
		_FakeLightDir("FakeLightDir",Vector) = (0.5, 1, 0.5, 0)

		//_ShadowStrength ("ShadowStrength", Range(0, 1)) = 0.5

		[Header(SSS)]
		//_SSSBaseIntensity ("SSSBaseIntensity", Range(0, 1)) = 0.1
		_SSSIntensity ("SSSIntensity", Range(0, 5)) = 1
		_SSSPower ("SSSPower", Range(0, 5)) = 1
		_SSSDistort("SSSDistortion", Range(0, 20)) = 10
		
		[Header(VolumeEdge)]
		_VolumeEdgeColor("VolumeEdgeColor", Color) = (1, 1, 1, 1)
		_VolumeEdgeIntensity ("VolumeEdgeIntensity", Float) = 1
		_VolumeEdgeWidth("VolumeEdgeWidth", Range(0, 0.01)) = 0.002
		
		[Header(Specular)]
		_SpecularIntensity ("SpecularIntensity", Float) = 1
		_MaxSpecularIntensity ("MaxSpecularIntensity", Float) = 30
		_Smoothness("Smoothness",Range(0.0, 1.0)) = 1.0
		_SpecularPerturbation ("SpecularPerturbation", Range(0.0, 2.0)) = 1.0
		_CameraOffset("CameraOffset", Float) = 0.0

		[Header(Reflection)]
		[NoScaleOffset] _ReflectionCubemap ("Reflection Cubemap", Cube) = "black" {}
		_ReflectionDistortion ("ReflectionDistortion", Range(0, 1)) = 0.2
		_ReflectionBlur ("ReflectionBlur", Range(0, 0.5)) = 0.0
		_ReflectionIntensity ("ReflectionIntensity", Range(0, 1)) = 0.5
		_ShoreReflectionDistortion ("ShoreReflectionDistortion", Range(0, 1)) = 0.03
		_ShoreReflectionIntensity ("ShoreReflectionIntensity", Range(0, 1)) = 0.4
		_FresnelPower ("FresnelPower", Range(0, 5)) = 0.5

		[Header(Refraction)]
		_RefractionDistortion ("RefractionDistortion", Range(0, 5)) = 0.2

		[Header(Caustics)]
		[NoScaleOffset]_CausticsTex ("CausticsTex", 2D) = "white" {}
		_CausticsScale ("CausticsScale", Float) = 0.1
		_CausticsFlowSpeed ("CausticsFlowSpeed", Float) = 1
		_CausticsIntensity ("CausticsIntensity", Float) = 1

		[Header(Foam)]
		_FoamColor ("FomaColor", Color) = (1, 1, 1, 1)
		_FoamColorIntensity ("_FoamColorIntensity", Range(0, 15)) = 1
		_FoamRange ("FoamRange", Float) = 1
		_FoamWaveSpeed ("FoamWaveSpeed", Float) = 0.2
		[NoScaleOffset]_FoamDistortNoiseTex ("FoamDistortNoiseTex", 2D) = "white" {}
		_DistortNoiseTexScale_Strength("DistortTexScale_Strength", Vector) = (0.1, 0.5, 0.15, 0)
		[NoScaleOffset]_FoamDisolveNoiseTex ("_FoamDisolveNoiseTex", 2D) = "white" {}
		_DisolveNoiseTexScale_DisolveAmount("DisolveTexScale_DisolveAmount", Vector) = (0.1, 0.05, 0.4, 0)
		[NoScaleOffset]_FoamGradientTex ("_FoamGradientTex", 2D) = "white" {}
		_FoamGradientTexScale("FoamNoiseTexScale", float) = 1
		
		[Header(ShallowWater)]
		_EdgeAlphaDistance("Edge Alpha Distance",Range(0,1)) = 0
		_EdgeAlphaIntensity("Edge Alpha Intensity",Range(0,1)) = 1

		//debug
		 [KeywordEnum(NoDebug, DepthRange, EdgeRange, Refraction, Reflection, SSS, Fresnel, NormalTS)] _DebugMode ("Debug Mode", Float) = 0
		[Enum(Off, 0, On, 1)] _zWrite("ZWrite", Float) = 1
	}
	SubShader 
	{
		Tags 
		{
			"RenderPipeline"="UniversalPipeline"
			"Queue"="Transparent"
		}

		HLSLINCLUDE
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
			#include "Assets/Scenes/RendererFeature/SSPR/ReusalbeCore/SSPRInclude.hlsl"
			#include "Waves.hlsl"

			CBUFFER_START(UnityPerMaterial)
			float _WaveStrength;
			float _NormalMapScale;
			float _NormalMapDistort;
			half _BumpScale;
			float _FlowSpeed;
			float4 _FlowDirection;
			float _MaxDepth;
			float _SideMaxDepth;
			float _EdgeWidth;
			float4 _FakeLightDir;
			float _FresnelPower;
			//half _ShadowStrength;
			//half _SSSBaseIntensity;
			half _SSSIntensity;
			half _SSSPower;
			half _SSSDistort;
			half3 _VolumeEdgeColor;
			half _VolumeEdgeIntensity;
			half _VolumeEdgeWidth;
			half _SpecularIntensity;
			half _MaxSpecularIntensity;
			half _Smoothness;
			half _SpecularPerturbation;
			float _CameraOffset;
			float _ReflectionDistortion;
			half _ReflectionBlur;
			half _ReflectionIntensity;
			float _ShoreReflectionDistortion;
			half _ShoreReflectionIntensity;
			float _RefractionDistortion;
			float _CausticsScale;
			float _CausticsFlowSpeed;
			float _CausticsIntensity;
			half4 _FoamColor;
			half _FoamColorIntensity;
			float _FoamRange;
			float _FoamWaveSpeed;
			float4 _DistortNoiseTexScale_Strength;
			float4 _DisolveNoiseTexScale_DisolveAmount;
			float _FoamGradientTexScale;
			//float _AttenuationDistance;
			//float _AttenuationSmooth;
			CBUFFER_END
			

			TEXTURE2D(_RampTexture);
			SAMPLER(sampler_RampTexture);

			TEXTURE2D(_NormalMap);
			SAMPLER(sampler_NormalMap);
	
			TEXTURE2D(_CameraOpaqueTexture);
			SAMPLER(sampler_CameraOpaqueTexture);

			TEXTURE2D(_CausticsTex);
			SAMPLER(sampler_CausticsTex);

			TEXTURE2D(_FoamDistortNoiseTex);
			SAMPLER(sampler_FoamDistortNoiseTex);
			
			TEXTURE2D(_FoamDisolveNoiseTex);
			SAMPLER(sampler_FoamDisolveNoiseTex);

			TEXTURE2D(_FoamGradientTex);
			SAMPLER(sampler_FoamGradientTex);

			TEXTURE2D(_CameraDepthTexture);
			SAMPLER(sampler_CameraDepthTexture);

			TEXTURECUBE(_ReflectionCubemap);
			SAMPLER(sampler_ReflectionCubemap);
			
			#ifdef _ENABLE_SHALLOWWATER_NORMAL
				TEXTURE2D(_ShallowWaterNormalRT);
				SAMPLER(sampler_ShallowWaterNormalRT);
				float _ShallowIntensity;
				float4 _SWMatParamse;
				int _ShallowWaterSize;
				float3 _TargetPosWS;
				float _EdgeAlphaDistance;
				float _EdgeAlphaIntensity;
			#endif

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
			
			float ComputeDepth(float2 screenUV,float positionCSW)
			{
				float DepthTex = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_PointClamp, screenUV).x;
				float linearDepth = LinearEyeDepth(DepthTex, _ZBufferParams);
				float waterDepth = linearDepth - positionCSW;
				return waterDepth;
			}
			
			inline void InitializeBRDFData_Custom(half3 albedo, half metallic, half3 specular, half smoothness, inout half alpha, out BRDFData outBRDFData)
			{
				half reflectivity = ReflectivitySpecular(specular);
				half oneMinusReflectivity = half(1.0) - reflectivity;
				half3 brdfDiffuse = albedo * oneMinusReflectivity;
				half3 brdfSpecular = specular;
				InitializeBRDFDataDirect(albedo, brdfDiffuse, brdfSpecular, reflectivity, oneMinusReflectivity, smoothness, alpha, outBRDFData);
			}

		ENDHLSL

		Pass 
		{
			Name "Water"
			ZWrite[_zWrite]

			HLSLPROGRAM
			#pragma vertex Vertex
			#pragma fragment Fragment

			//Unity global keywords
			//#pragma multi_compile _ _MAIN_LIGHT_SHADOWS
			//#pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
			//#pragma multi_compile _ _SHADOWS_SOFT
			 #pragma multi_compile _ _MobileSSPR
			#pragma multi_compile _ _ENABLE_SHALLOWWATER_NORMAL
			#pragma shader_feature _ENABLEWAVE

			#pragma shader_feature _DEBUGMODE_NODEBUG _DEBUGMODE_DEPTHRANGE _DEBUGMODE_EDGERANGE _DEBUGMODE_REFRACTION _DEBUGMODE_REFLECTION _DEBUGMODE_SSS _DEBUGMODE_FRESNEL _DEBUGMODE_NORMALTS

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing

			struct Attributes 
			{
				float4 positionOS	: POSITION;
				float3 normal		: NORMAL;
				float4 tangent		: TANGENT;
				float2 uv			: TEXCOORD0;
				half4 color			: COLOR;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct Varyings 
			{
				float4 positionCS 		: SV_POSITION;
				float4 TtoW0			: TEXCOORD0;
				float4 TtoW1			: TEXCOORD1;
				float4 TtoW2			: TEXCOORD2;
				//float4 viewDirWS		: TEXCOORD3;
				float3 vNormalWS		: TEXCOORD3;
				float4 positionSS		: TEXCOORD4;
				float4 normalMapUv		: TEXCOORD5;
				//float waveYOffset01	: TEXCOORD6;
				//float verticalMask	: TEXCOORD6;
				float3 uv_waveHeight	: TEXCOORD6;
				// #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
				// float4 shadowCoord 		: TEXCOORD7;
				// #endif
				//half4 color				: COLOR;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};
			
			Varyings Vertex(Attributes IN) 
			{
				Varyings OUT;
				UNITY_SETUP_INSTANCE_ID(IN);
				UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

				VertexNormalInputs normalInput = GetVertexNormalInputs(IN.normal, IN.tangent);
				float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
				//float4 posCS = TransformWorldToHClip(posWS);
				OUT.vNormalWS = normalInput.normalWS;
				//float _VerticalThreshold =  1;
				//float _VerticalSmooth = 0.001;
				float verticalMask = smoothstep(0.98, 1.0, saturate(dot(float3(0.0, 1.0, 0.0), normalInput.normalWS))); 
				#if defined(_ENABLEWAVE)
					GerstnerWaveResult wave =SampleWaves(posWS, _WaveStrength * IN.color.r);// SampleWaves(posWS, verticalMask * _WaveStrength * IN.color);
				#else
					GerstnerWaveResult wave;
					wave.offsetWS = 0;
					wave.tangentWS = normalInput.tangentWS;// half3(1.0, 0.0, 0.0);
					wave.bitangentWS = normalInput.bitangentWS;//half3(0.0, 0.0, 1.0);
					wave.normalWS = normalInput.normalWS;//half3(0.0, 1.0, 0.0);
				#endif
				posWS += wave.offsetWS;

				OUT.positionCS = TransformWorldToHClip(posWS);

				float3 finalNormal = lerp(normalInput.normalWS, wave.normalWS, verticalMask);
				float3 finaltangentWS = lerp(normalInput.tangentWS, wave.tangentWS, verticalMask);
				float3 finalbitangentWS = lerp(normalInput.bitangentWS, wave.bitangentWS, verticalMask);

				OUT.TtoW0 = float4(finaltangentWS.x, finalbitangentWS.x, finalNormal.x, posWS.x);
				OUT.TtoW1 = float4(finaltangentWS.y, finalbitangentWS.y, finalNormal.y, posWS.y);
				OUT.TtoW2 = float4(finaltangentWS.z, finalbitangentWS.z, finalNormal.z, posWS.z);
				OUT.positionSS = ComputeScreenPos(OUT.positionCS);

				_FlowSpeed *= 0.1;
				float2 normalUV0 = posWS.xz *_NormalMapScale * 0.1 + _Time.y * _FlowSpeed * _FlowDirection.xy;
				float2 normalUV1 = 4 * posWS.xz *_NormalMapScale * 0.1 + _Time.yy * _FlowSpeed * 2 * _FlowDirection.zw;
				OUT.normalMapUv.xy = normalUV0;
				OUT.normalMapUv.zw = normalUV1;
				//OUT.waveYOffset01 = saturate(wave.offsetWS.y / _MaxWaveHeight * 0.5 + 0.5);
				//OUT.verticalMask = verticalMask;

				//OUT.waveHeight =saturate(wave.offsetWS.y * 5 + 0.5);
				float waveHeight = length(max(wave.offsetWS, 0.0));
				waveHeight= saturate(waveHeight * waveHeight * 5 + 0.3);
				OUT.uv_waveHeight = float3(IN.uv, waveHeight);

				//OUT.color = IN.color;
				// #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
				// 	OUT.shadowCoord = TransformWorldToShadowCoord(posWS);
				// #endif
				return OUT;
			}

			half4 Fragment(Varyings IN) : SV_Target 
			{

				UNITY_SETUP_INSTANCE_ID(IN);
				//return IN.color;
				//折射 + 散射 + 反射 + 高光 + 泡沫
				float2 screenUV = IN.positionSS.xy / IN.positionSS.w;
				float3 posWS = float3(IN.TtoW0.w, IN.TtoW1.w, IN.TtoW2.w);
				half3 waveNormal = normalize(half3(IN.TtoW0.z, IN.TtoW1.z, IN.TtoW2.z)); //采样法线贴图前的法线
				float3 cameraForwardWS = UNITY_MATRIX_I_V[2].xyz;//normalize(UNITY_MATRIX_I_V[2].xyz);
				half3 viewDirWS = normalize(float3(_WorldSpaceCameraPos + cameraForwardWS * lerp(0.0, _CameraOffset, UNITY_MATRIX_P[3][3])- posWS));//只有正交相机应用偏移
				half3 upNormal = half3(0.0, 1.0, 0.0);
				//float verticalMask = IN.verticalMask;
				float verticalMask = smoothstep(0.9, 1.0, saturate(dot(float3(0.0, 1.0, 0.0), normalize(IN.vNormalWS)))); 
				float invMaxDepth = 1.0 / (lerp(_SideMaxDepth, _MaxDepth, verticalMask));
				// float4 shadowCoords = 0.0;
				// #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
				// 	shadowCoords = IN.shadowCoord;
				// #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
				// 	shadowCoords = TransformWorldToShadowCoord(posWS);
				// #endif
				//Light mainLight = GetMainLight(shadowCoords, posWS, 1.0);
				//mainLight.shadowAttenuation = lerp(1.0, mainLight.shadowAttenuation, _ShadowStrength);
				Light mainLight = GetMainLight();
				mainLight.direction = lerp(mainLight.direction, _FakeLightDir.xyz, _FakeLightDir.w);
				half3 attenuatedLightColor = mainLight.color * (mainLight.distanceAttenuation * mainLight.shadowAttenuation);

				//scene pos
				float3 scenePosWS = DepthToPosWS(screenUV);
				float waveSceneDis = length(scenePosWS - posWS);
				float waveSceneDis01 = saturate(waveSceneDis * invMaxDepth);
				float waveSceneYDis = posWS.y - scenePosWS.y;

				//normal map
				// _BumpScale =_BumpScale * saturate(waveSceneDis * 0.25 + 0.25);
				// float2 normalUV0 = IN.normalMapUv.xy;
				// half4 packNormal0 = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, normalUV0);
				// half3 unpackNormal0 = UnpackNormalScale(packNormal0, _BumpScale);
				// float2 normalUV1 = IN.normalMapUv.zw;
				// half4 packNormal = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, normalUV1);
				// half3 unpackNormal1 = UnpackNormalScale(packNormal, _BumpScale * 0.5);
				// half3 normalTS = float3(unpackNormal0.xy + unpackNormal1.xy, unpackNormal0.z * unpackNormal1.z); //http://wiki.amplify.pt/index.php?title=Unity_Products:Amplify_Shader_Editor/Blend_Normals
				// half3 normalWS = normalize(float3(dot(IN.TtoW0.xyz, normalTS), dot(IN.TtoW1.xyz, normalTS), dot(IN.TtoW2.xyz, normalTS)));

				//normal map
				_BumpScale =_BumpScale * saturate(waveSceneDis * 0.25 + 0.25);
				float2 normalUV0 = IN.normalMapUv.xy;
				float2 normalUV1 = IN.normalMapUv.zw;

				half4 normaslOffset = (SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, normalUV0) + SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, normalUV1)) * 0.5;
				normaslOffset.xyz = UnpackNormalScale(normaslOffset, _NormalMapDistort * 0.1);

				half4 packNormal0 = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, normalUV0 + normaslOffset.xy);
				half3 unpackNormal0 = UnpackNormalScale(packNormal0, _BumpScale * verticalMask);
				half4 packNormal = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, normalUV1 - normaslOffset.xy);
				half3 unpackNormal1 = UnpackNormalScale(packNormal, _BumpScale * 0.5 * verticalMask);
				half3 normalTS = float3(unpackNormal0.xy + unpackNormal1.xy, unpackNormal0.z * unpackNormal1.z); 
				half3 normalWS = normalize(float3(dot(IN.TtoW0.xyz, normalTS), dot(IN.TtoW1.xyz, normalTS), dot(IN.TtoW2.xyz, normalTS)));


				float2 shallowDisturbCaustics = float2(0,0);
				// 水交互
				#ifdef _ENABLE_SHALLOWWATER_NORMAL
					float HCircleRadius = 1;
					float ShallowIntensity = 1;
					// 计算UV
					float2 shallowUV = (posWS.xz - _SWMatParamse.xy) * _SWMatParamse.w + 0.5;
					shallowUV = clamp(shallowUV, 0.0, 1.0);

					float3 shallowNormal = 0;
					shallowNormal.xz = SAMPLE_TEXTURE2D_LOD(_ShallowWaterNormalRT, sampler_LinearClamp, shallowUV, 0).rg ;
					shallowNormal.xz = shallowNormal.xz * ShallowIntensity;
					//shallowNormal.xz += 0.5;
					//shallowNormal = normalize(shallowNormal);

					shallowUV = 0.5-abs(shallowUV-0.5);
					float shallowdistance = min(shallowUV.r,shallowUV.y);
					float circle = saturate(HCircleRadius -distance(_TargetPosWS.xz, posWS.xz));
					float depth = ComputeDepth(screenUV,IN.positionCS.w);
					float edgeAlpha = saturate((1 - saturate(depth - _EdgeAlphaDistance)) * _EdgeAlphaIntensity);
					shallowdistance = saturate(shallowdistance * 4)- saturate(circle*2) - edgeAlpha;
					shallowdistance = saturate(shallowdistance);

					shallowNormal.xz = lerp(float2(0,0), shallowNormal.xz, shallowdistance);
					shallowDisturbCaustics = shallowNormal.xz;
					normalWS.xz = normalWS.xz + shallowNormal.xz;
					normalWS = normalize(normalWS);

				//return float4(shallowNormal,1);

				#endif	
				

				//caustics
				_CausticsScale *= 0.1;
				float2 causticsUVOffset = _Time.x * _CausticsFlowSpeed;
				float2 causticsUV0 = scenePosWS.xz * _CausticsScale + causticsUVOffset + shallowDisturbCaustics;
				float2 causticsUV1 = -scenePosWS.xz * _CausticsScale + causticsUVOffset + shallowDisturbCaustics;
				half3 causticsColor0 = SAMPLE_TEXTURE2D(_CausticsTex, sampler_CausticsTex, causticsUV0).rgb;
				half3 causticsColor1 = SAMPLE_TEXTURE2D(_CausticsTex, sampler_CausticsTex, causticsUV1).rgb;
				half3 causticsColor = min(causticsColor0, causticsColor1) * max(0, _CausticsIntensity);
				causticsColor = causticsColor * attenuatedLightColor;

				//refraction
				float2 distortionOffset = normalTS.xy * _RefractionDistortion * 0.05;// * saturate(waveSceneDis * 0.02);
				float2 refractionUV = screenUV + distortionOffset;
				float3 distortionScenePosWS = DepthToPosWS(refractionUV);
				float waterSceneDisY = saturate((posWS.y - distortionScenePosWS.y) * 10000);//水面以上的物体不会被扭曲
				refractionUV = screenUV + distortionOffset * waterSceneDisY;
				scenePosWS = lerp(scenePosWS, distortionScenePosWS, waterSceneDisY);
				//waveSceneDis = length(scenePosWS - posWS);
				half3 sceneColor = SAMPLE_TEXTURE2D(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, refractionUV).rgb;
				half4 absorptionColor = SAMPLE_TEXTURE2D(_RampTexture, sampler_RampTexture, float2(waveSceneDis01, 0.125));
				half4 sideAbsorptionColor = SAMPLE_TEXTURE2D(_RampTexture, sampler_RampTexture, float2(waveSceneDis01, 0.625));
				absorptionColor = lerp(sideAbsorptionColor, absorptionColor, verticalMask);
				//half3 refractionColor = (causticsColor * (1.0 - waveSceneDis01)+ sceneColor) * absorptionColor;
				half3 refractionColor = lerp(causticsColor + sceneColor, absorptionColor.rgb, absorptionColor.a);

				//reflection
				half3 reflectionNormal = lerp(waveNormal, normalWS, _ReflectionDistortion);
				half3 reflectionVector = reflect(-viewDirWS, reflectionNormal);
				half mip = PerceptualRoughnessToMipmapLevel(_ReflectionBlur);
				//half3 reflectionColor = GlossyEnvironmentReflection(reflectionVector, _ReflectionBlur, 1.0).rgb;
				half3 reflectionColor = SAMPLE_TEXTURECUBE_LOD(_ReflectionCubemap, sampler_ReflectionCubemap, reflectionVector, mip).rgb;
				SSPR(reflectionColor,_ShoreReflectionIntensity, screenUV + reflectionNormal.xz * _ShoreReflectionDistortion);
				reflectionColor *= _ReflectionIntensity;

				//fresnel
				//float fresnel = pow(1 - saturate(dot(reflectionNormal, viewDirWS)), _FresnelPower);
				float fresnel = pow(1 - saturate(dot(upNormal, viewDirWS)), _FresnelPower);
				fresnel = pow(1 - saturate(dot(lerp(reflectionNormal, upNormal, fresnel), viewDirWS)), _FresnelPower);//使远处反射平缓
				fresnel = saturate(fresnel + _ShoreReflectionIntensity);
				half verticalFresnel = pow(1 - saturate(dot(reflectionNormal, viewDirWS)), _FresnelPower);
				fresnel = lerp(verticalFresnel, fresnel, verticalMask);		
				
				//half3 GI = SampleSH(IN.normal);
				half3 GI = half3(unity_SHAr.w, unity_SHAg.w, unity_SHAb.w);
				half3 scatterColor = SAMPLE_TEXTURE2D(_RampTexture, sampler_RampTexture, float2(waveSceneDis01, 0.375)).rgb;
				half3 sideScatterColor = SAMPLE_TEXTURE2D(_RampTexture, sampler_RampTexture, float2(waveSceneDis01, 0.875)).rgb;
				scatterColor = lerp(sideScatterColor, scatterColor, verticalMask);
				//diffuse
				// half3 diffuseLighting = saturate(dot(mainLight.direction, waveNormal)) * attenuatedLightColor;
				// //half3 diffuseLighting = saturate(dot(mainLight.direction, upNormal)) * attenuatedLightColor;
				// half3 diffuseColor = (diffuseLighting + GI) * scatterColor;

				//SSS
				// half3 sssLighting = pow(abs(saturate(dot(viewDirWS, -mainLight.direction)) * IN.waveYOffset01), _SSSRange) * _SSSIntensity * 5 * attenuatedLightColor;
				// half3 sssColor = sssLighting * scatterColor;
				float3 H = normalize(mainLight.direction + normalWS * _SSSDistort);
				float VdotH = pow(saturate(dot(viewDirWS, -H)),_SSSPower);
				//half3 sssLighting  = attenuatedLightColor * saturate( _SSSIntensity * (VdotH + GI) * waveSceneDis * invMaxDepth);
				//half3 sssLighting  = attenuatedLightColor * saturate( _SSSIntensity * (VdotH + _SSSBaseIntensity) * waveSceneDis * invMaxDepth);
				//half3 sssLighting  = attenuatedLightColor * saturate( _SSSIntensity * (VdotH + 0.1) * waveSceneDis * invMaxDepth);
				half3 sssLighting  = attenuatedLightColor * saturate( _SSSIntensity * (VdotH + 0.1));
				half3 sssColor = sssLighting * scatterColor;

				//specular
				// BRDFData brdfData;
				// half alpha = 1;
				// half3 specularNormal = lerp(waveNormal, normalWS, _SpecularPerturbation);
				// specularNormal = normalize(specularNormal);
				// InitializeBRDFData(half3(0, 0, 0), 0, half3(1, 1, 1), 0.95, alpha, brdfData);
				// half specularTerm = DirectBRDFSpecular(brdfData, specularNormal, mainLight.direction, viewDirWS);
				// half3 specularColor = attenuatedLightColor *  specularTerm * brdfData.specular * _SpecularIntensity;

				half3 specularNormal =lerp(waveNormal, normalWS, _SpecularPerturbation);
				specularNormal = normalize(specularNormal);
				half NdotL = saturate(dot(specularNormal, mainLight.direction));
				half3 radiance = mainLight.color * (mainLight.distanceAttenuation * mainLight.shadowAttenuation) * NdotL;
				BRDFData brdfData;
				half alpha = 1;
				//half f0 = half3(_SpecularIntensity, _SpecularIntensity, _SpecularIntensity);
				half f0 = half3(0.02, 0.02, 0.02);
				InitializeBRDFData_Custom(half3(0, 0, 0), 0, f0, _Smoothness, alpha, brdfData);
				//InitializeBRDFData_1(half3(0, 0, 0), 0, half3(1, 1, 1), 1, alpha, brdfData);
				half specularTerm = DirectBRDFSpecular(brdfData, specularNormal, mainLight.direction, viewDirWS);
				half3 specularColor = radiance *  specularTerm * brdfData.specular *_SpecularIntensity;
				specularColor = min(specularColor, _MaxSpecularIntensity);

				//foam
				half foamDistortNoise = SAMPLE_TEXTURE2D(_FoamDistortNoiseTex, sampler_FoamDistortNoiseTex, posWS.xz * _DistortNoiseTexScale_Strength.xy * 0.1).r * _DistortNoiseTexScale_Strength.z;
				half foamDisolveNoise = SAMPLE_TEXTURE2D(_FoamDisolveNoiseTex, sampler_FoamDisolveNoiseTex, posWS.xz * _DisolveNoiseTexScale_DisolveAmount.xy * 0.1).r ;
				float foamRange = 1 - saturate(waveSceneYDis / max(0.0001, _FoamRange));
				 //float2 fomaUV = float2(foamRange * _FoamGradientTexScale - _Time.y * _FoamWaveSpeed, 0) + foamDistortNoise;
				float2 fomaUV = float2(0.5, foamRange * _FoamGradientTexScale - _Time.y * _FoamWaveSpeed) + foamDistortNoise;
				// half foamGradient = 1.0 - SAMPLE_TEXTURE2D(_FoamGradientTex, sampler_FoamGradientTex, fomaUV).r;
				half foamGradient =SAMPLE_TEXTURE2D(_FoamGradientTex, sampler_FoamGradientTex, fomaUV).r;
				// foamGradient = smoothstep(0.0, 1.1, foamGradient - foamDisolveNoise * _DisolveNoiseTexScale_DisolveAmount.z);
				foamDisolveNoise = foamDisolveNoise * foamDisolveNoise;//pow(foamDisolveNoise, 2);
				foamGradient = saturate(foamGradient - foamDisolveNoise * _DisolveNoiseTexScale_DisolveAmount.z);
				foamGradient = saturate(foamGradient * 100);
				//foamGradient = smoothstep(_DisolveNoiseTexScale_DisolveAmount.z, 1.1, foamGradient - foamDisolveNoise);

				// half3 foamColor = foamGradient * foamRange  * _FoamColorIntensity * _FoamColor.a * _FoamColor.rgb * (attenuatedLightColor + GI) * verticalMask;
				half3 foamColor =_FoamColor.rgb * (attenuatedLightColor + GI);
				half fomaMask = saturate(foamGradient * foamRange  * _FoamColorIntensity * _FoamColor.a * verticalMask);

				// float3 ddxNormal = ddx(IN.vNormalWS);
				//float3 ddyNormal = ddy(IN.vNormalWS);
				//float normalGrad = length(ddxNormal) + length(ddyNormal);
				// float edge =max(0, (normalGrad - _NormalThreshold));// (normalGrad > _NormalThreshold);
				float2 uv = IN.uv_waveHeight.xy;
				float2 edge = smoothstep(_VolumeEdgeWidth, 0.0, uv) + smoothstep(1.0 - _VolumeEdgeWidth, 1.0, uv);
				edge.x = edge.x + edge.y;
				edge.x = saturate(edge.x * IN.uv_waveHeight.z * _VolumeEdgeIntensity);
				half3 edgeColor = _VolumeEdgeColor *  edge.x;

				half3 finalColor =  lerp(refractionColor, reflectionColor, fresnel) + specularColor + sssColor + edgeColor;
				finalColor = lerp(finalColor, foamColor, fomaMask);
				half edgeArea = 1.0 - saturate(waveSceneYDis / _EdgeWidth);
				edgeArea = edgeArea * edgeArea ;
				finalColor = lerp(finalColor, sceneColor, edgeArea) ;

				#if defined(_DEBUGMODE_DEPTHRANGE)
					return half4(waveSceneDis01.xxx, 1);
				#elif defined(_DEBUGMODE_EDGERANGE)
					return edgeArea;
				#elif defined(_DEBUGMODE_REFRACTION)
					//return half4(refractionColor * (1.0 - fresnel), 1);
					return half4(refractionColor, 1);
				#elif  defined(_DEBUGMODE_REFLECTION)
					//return half4(reflectionColor * fresnel, 1);
					return half4(reflectionColor, 1);
				#elif  defined(_DEBUGMODE_SSS)
					return half4(sssColor, 1);
				#elif  defined(_DEBUGMODE_FRESNEL)
					return half4(fresnel,fresnel,fresnel, 1);
				#elif  defined(_DEBUGMODE_NORMALTS)
					return half4(normalTS * 0.5 + 0.5, 1);
				#endif
				return half4(finalColor, 1.0);
			}
			ENDHLSL
		}
	}
}
