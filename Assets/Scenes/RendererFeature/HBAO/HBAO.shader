Shader "Hidden/Universal Render Pipeline/HBAO" 
{
	SubShader
	{
		Cull Off
		ZWrite Off
		ZTest Always

		HLSLINCLUDE
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
			//#include "UnityCG.cginc"

			// 注入到每个 Pass，保持 keyword space 一致（global multi_compile，非 multi_compile_local）
			#pragma multi_compile __ _AO_MASK
			#pragma multi_compile __ _HBAO_USE_PREVIOUS_AO
			#pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

			TEXTURE2D(_CameraOpaqueTexture);	SAMPLER(sampler_CameraOpaqueTexture);
			TEXTURE2D(_AO_NoiseTex);			SAMPLER(sampler_AO_NoiseTex);
			TEXTURE2D(_GlabalMaskTexture);		SAMPLER(sampler_GlabalMaskTexture);
			TEXTURE2D(_PreviousAoRT);			SAMPLER(sampler_PreviousAoRT);			// 历史 AO 双缓冲

			float4 _CameraDepthTexture_TexelSize;
			float4 _AO_NoiseTex_TexelSize;

			float4x4 _Matrix_V;		// 相机 worldToCamera
			float4 _TexelSize;		// 全屏分辨率
			float4 _Param;			// Intensity / Radius / Atten / Bias
			float4 _AO_Params;		// AOTextureSize 下采样倍数（1/2/3） / AoDistance / 缩放系数 / BlurRadius

			float4x4 _InvV;			// 时域相关 Volume
			float4x4 _PreVP;

			#define PI            	3.14159265359f
			#define FLT_EPSILON     1.192092896e-07

			#ifdef _AO_MASK
				#define MASK_AO_Disable (1 << 0)

				bool CheckMask(int mask, int flag) 
				{ 
					return (mask & flag) != 0; 
				}
			#endif

			struct HBAOAttributes
			{
				float4 positionOS : POSITION;
				float2 uv : TEXCOORD0;
			};

			struct HBAOVaryings
			{
				float2 uv : TEXCOORD0;
				float4 positionCS : SV_POSITION;
			};

			static float2 poissonDisk[16] = 
			{
				float2(-0.94201624, -0.39906216),
				float2(0.94558609, -0.76890725),
				float2(-0.094184101, -0.92938870),
				float2(0.34495938, 0.29387760),
				float2(-0.91588581, 0.45771432),
				float2(-0.81544232, -0.87912464),
				float2(-0.38277543, 0.27676845),
				float2(0.97484398, 0.75648379),
				float2(0.44323325, -0.97511554),
				float2(0.53742981, -0.47373420),
				float2(-0.26496911, -0.41893023),
				float2(0.79197514, 0.19090188),
				float2(-0.24188840, 0.99706507),
				float2(-0.81409955, 0.91437590),
				float2(0.19984126, 0.78641367),
				float2(0.14383161, -0.14100790)
			};

			float3 viewSpacePosAtScreenUV(float2 uv)
			{
				float3 viewSpaceRay = mul(unity_CameraInvProjection, float4(uv * 2.0 - 1.0, 1.0, 1.0) * _ProjectionParams.z).xyz;
				float rawDepth = SampleSceneDepth(uv);
				return viewSpaceRay * Linear01Depth(rawDepth, _ZBufferParams) * float3(1, 1, -1);
			}

			float3 viewSpacePosAtScreenUV(float2 uv, out bool skybox)
			{
				float3 viewSpaceRay = mul(unity_CameraInvProjection, float4(uv * 2.0 - 1.0, 1.0, 1.0) * _ProjectionParams.z).xyz;
				float rawDepth = SampleSceneDepth(uv);

				#if (UNITY_REVERSED_Z)
					skybox = (rawDepth == 0);
				#else
					skybox = (rawDepth == 1);
				#endif

				return viewSpaceRay * Linear01Depth(rawDepth, _ZBufferParams) * float3(1, 1, -1);
			}

			float3 WorldSpacePosAtScreenUV(float2 uv)
			{
				float3 worldSpaceRay = mul(unity_MatrixInvVP, float4(uv * 2.0 - 1.0, 1.0, 1.0) * _ProjectionParams.z).xyz;
				float rawDepth = SampleSceneDepth(uv);
				return _WorldSpaceCameraPos.xyz + worldSpaceRay * Linear01Depth(rawDepth, _ZBufferParams);
			}

			float hash(float2 pos)
			{
				return frac(sin(dot(pos.xy, float2(12.9898, 78.233))) * 43758.5453123);
			}

			float hash(float3 pos)
			{
				return frac(sin(dot(pos.xy, float2(12.9898, 78.233))) * 43758.5453123 * pos.z);
			}

			inline half ComputeDistanceFade(const half distance)
			{
				float4 _SSAO_FadeParams = 0;
				return saturate(max(0, distance - _SSAO_FadeParams.x) * _SSAO_FadeParams.y);
			}

			half IntegrateArc_CosWeight(half2 h, half n)
			{
				half2 Arc = -cos(2 * h - n) + cos(n) + 2 * h * sin(n);
				return 0.25 * (Arc.x + Arc.y);
			}

			inline float FallOff(float dist, float radius)
			{
				return 1 - dist / radius;
			}

			inline float SimpleAO(float3 pos, float3 stepPos, float3 normal, inout float top, float radius)
			{
				float3 h = stepPos - pos;
				float dist = max(1e-4, sqrt(dot(h, h)));
				float sinBlock = dot(normal, h) / dist;
				float diff = max(sinBlock - top, 0);
				top = max(sinBlock, top);
				return diff * saturate(FallOff(dist, radius));
			}

			// 是否在屏幕范围内
			bool InRange(float2 uv)
			{
				return uv.x <= 1 && uv.y <= 1 && uv.x >= 0 && uv.y >= 0;
			}
		

			// 没有用到的观察空间位置获取路径
			inline float FetchDepth(float2 uv)
			{
				return SampleSceneDepth(uv + _CameraDepthTexture_TexelSize.xy / _AO_Params.x); 
			}
			inline float3 FetchViewPosByDepth(float d, float2 uv, float4 camParams)
			{
				float depth = LinearEyeDepth(d, _ZBufferParams);
				return float3((uv * camParams.xy + camParams.zw) * depth, depth);
			}
			float3 FetchViewPos(float2 uv, float4 camParams)
			{
				float depth = LinearEyeDepth(FetchDepth(uv), _ZBufferParams);
				return float3((uv * camParams.xy + camParams.zw) * depth, depth);
			}

		ENDHLSL

		// 00 HBAO
		Pass 
		{
			Name "HBAO"

			HLSLPROGRAM

			#pragma vertex vert
			#pragma fragment frag

			HBAOVaryings vert(HBAOAttributes v)
			{
				HBAOVaryings o;
				o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
				o.uv = v.uv;
				return o;
			}

			float4 frag(HBAOVaryings input) : SV_Target
			{
				// skybox、Mask 部分直接返回 1，不计算 AO
				bool skybox = false;
				bool calculateAO = true;
				#ifdef _AO_MASK
					int aoMask = (int)(SAMPLE_TEXTURE2D(_GlabalMaskTexture, sampler_GlabalMaskTexture, input.uv).r * 255.0 + 0.5 / 255.0);
					calculateAO = !CheckMask(aoMask, MASK_AO_Disable);
				#endif
				float3 viewPos = viewSpacePosAtScreenUV(input.uv, skybox);
				calculateAO = calculateAO && !skybox;

				float _AOStrengh = _Param.x;	
				//float _SampleRadius = _Param.y *_AO_Params.x * _AO_Params.z;	
				float _SampleRadius = _Param.y;	
				float _AttenRadius = _Param.z;	// 距离衰减系数，与周围像素距离越远衰减越明显
				float _AngleBias = _Param.w;

				float ao = 0;
				
				const int STEPS = 2;
				const int DIRECTION = 3;
				UNITY_BRANCH
				if (!calculateAO)
				{
					return 1;
				}

				float3 normalWS = SampleSceneNormals(input.uv);
				float3 normalVS = mul(_Matrix_V, float4(normalWS, 0.0)).xyz;
				normalVS.z *= -1;

				float stepSize = lerp(_SampleRadius * 1000 / viewPos.z, _SampleRadius * 100, saturate(viewPos.z / 500));
				_AttenRadius = lerp(_AttenRadius, _AttenRadius * viewPos.z, saturate(viewPos.z / (_AO_Params.y * 20)));

				float delta = 2.0 * PI / DIRECTION;	// 两个方向之间的夹角
				float rnd = InterleavedGradientNoise((input.positionCS.xy - 0.5), _Time.w);	// 时域 IGN
				float angleBias = rnd * 2 * PI;

				UNITY_LOOP
				for (int i = 0; i < DIRECTION; ++i)
				{
					float angle = delta * i + angleBias;
					float cosAngle, sinAngle;
					sincos(angle, sinAngle, cosAngle);
					float2 dir = float2(cosAngle, sinAngle);
					float stepSizeIncrenment = stepSize;
					float rayPixel = stepSizeIncrenment * (1 + rnd);
					float top = _AngleBias;

					UNITY_LOOP
					for (int j = 0; j < STEPS; ++j)
					{
						float2 stepUV = round(rayPixel * dir) * _TexelSize.xy + input.uv;
						stepUV = (floor(stepUV * _CameraDepthTexture_TexelSize.zw) + 0.5) * _CameraDepthTexture_TexelSize.xy;
			
						float3 stepViewPos = viewSpacePosAtScreenUV(stepUV);
						ao += InRange(stepUV) ? SimpleAO(viewPos, stepViewPos, normalVS, top, _AttenRadius) : 0;
						rayPixel += stepSizeIncrenment;
					}
				}

				ao /= 1 * DIRECTION;
				ao = 1 - ao;
				float col = pow(ao, _AOStrengh);

			#ifdef _HBAO_USE_PREVIOUS_AO
				float4 historyNDC = mul(_PreVP, mul(_InvV, float4(viewPos * float3(1, 1, -1), 1)));
				historyNDC /= historyNDC.w;
				historyNDC.xy = historyNDC.xy * 0.5f + 0.5f;
				half4 previousAO = InRange(historyNDC.xy) ? SAMPLE_TEXTURE2D(_PreviousAoRT, sampler_PreviousAoRT, historyNDC.xy) : 1;
				float diff = abs(previousAO - col);
				return lerp(float4(col, col, col, col), previousAO, saturate(0.9 - diff));
			#else
				return float4(col, col, col, col);
			#endif
			}
			ENDHLSL
		}

		// 01 DownSample
		Pass 
		{
			Name "DownSample"
			ZTest Always ZWrite On ColorMask 0

			HLSLPROGRAM

			#pragma vertex vert
			#pragma fragment frag
			
			float4 _CurrentFrameScaleOffsetNoise;	//
			float4 _AoTexelSize;					// 1/AORTpixel_x; 1/AORTpixel_y; AORTpixel_x; AORTpixel_y

			HBAOVaryings vert(HBAOAttributes v)
			{
				HBAOVaryings o;
				o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
				o.uv = v.uv;
				return o;
			}

			float frag(HBAOVaryings input) : SV_Depth
			{
				float kAlignSize = _CurrentFrameScaleOffsetNoise.x;		// 4
				float2 phaseXY = _CurrentFrameScaleOffsetNoise.yz * kAlignSize;		// _CurrentFrameScaleOffsetNoise.yz：0、0.25
				//float rnd = _CurrentFrameScaleOffsetNoise.w;

				float2 uv = frac(input.positionCS.xy * _AoTexelSize.xy);

				float2 offset = floor(input.positionCS.xy * _AoTexelSize.xy) * 2;	// floor 向下取整
				phaseXY += offset;

				uv = uv 
					- (1.5 + 0) * _CameraDepthTexture_TexelSize.xy 
					+ phaseXY * _CameraDepthTexture_TexelSize.xy;
				float depth = SampleSceneDepth(uv);

				//return uv.y;

				return depth;
			}		
			
			ENDHLSL
		}

		// 02 SplitAo
		Pass 
		{
			Name "SplitAo"

			HLSLPROGRAM

			#pragma vertex vert
			#pragma fragment frag

			TEXTURE2D_FLOAT(_LRDTexture);	SAMPLER(sampler_LRDTexture);

			float4 _LRDTexture_TexelSize;
			float4 _CurrentFrameScaleOffsetNoise;
			float4 _CurrentFramePhsyicalScaleOffsetNoise;
			float4 _AoTexelSize;

			HBAOVaryings vert(HBAOAttributes v)
			{
				HBAOVaryings o;
				o.positionCS = float4(v.positionOS.xyz, 1);
				o.positionCS.y *= _ScaleBiasRt.x;
				o.uv = v.uv;
				return o;
			}

			float getRawDepth_LRD(float2 uv) 
			{ 
				return SAMPLE_TEXTURE2D_LOD(_LRDTexture, sampler_LRDTexture, uv, 0).r; 
			}

			float3 viewSpacePosAtScreenUV_LRD(float2 uv, float2 screenUV, float2 physicalYZ, out bool skybox)
			{
				float3 viewSpaceRay = mul(unity_CameraInvProjection, float4(screenUV * 2.0 - 1.0, 1.0, 1.0) * _ProjectionParams.z).xyz;

				float2 coord = (uv * _AoTexelSize.zw);
				float2 lrdUV = _LRDTexture_TexelSize.xy * (coord + physicalYZ * 2 * _AoTexelSize.zw);
				float rawDepth = getRawDepth_LRD(lrdUV);

				#if (UNITY_REVERSED_Z)
					skybox = (rawDepth == 0);
				#else
					skybox = (rawDepth == 1);
				#endif

				return viewSpaceRay * Linear01Depth(rawDepth, _ZBufferParams) * float3(1, 1, -1);
			}

			float3 viewSpacePosAtScreenUV_LRD(float2 uv, float2 screenUV, float2 physicalYZ)
			{
				float3 viewSpaceRay = mul(unity_CameraInvProjection, float4(screenUV * 2.0 - 1.0, 1.0, 1.0) * _ProjectionParams.z).xyz;
				float rawDepth = getRawDepth_LRD(uv * 0.5 + physicalYZ);

				#if !UNITY_REVERSED_Z
					//rawDepth = 1 - rawDepth;
				#endif

				return viewSpaceRay * Linear01Depth(rawDepth, _ZBufferParams) * float3(1, 1, -1);
			}

			float4 frag(HBAOVaryings input) : SV_Target
			{
				bool calculateAO = true;
				float _AOStrengh = _Param.x;
				float _SampleRadius = _Param.y * (_CameraDepthTexture_TexelSize.z * _AO_Params.z / 1920.0) * _AO_Params.x;
				float _AttenRadius = _Param.z;
				float _AngleBias = _Param.w;
				const int STEPS = 4;
				const int DIRECTION = 4;
				float ao = 0;
				bool skybox = false;

				// 图集 UV → 象限 / 象限内逻辑 UV（uv=1 时用减法而不是 frac，避免落到 0）
				float2 quadrant = min(floor(input.uv * 2.0), 1.0);
				float2 localUV = input.uv * 2.0 - quadrant;

				int frame = (int)_CurrentFramePhsyicalScaleOffsetNoise.w;
				float halfSize = _CurrentFramePhsyicalScaleOffsetNoise.x;
				float kAlignSize = _CurrentFrameScaleOffsetNoise.x;

				float phaseX = quadrant.x * 2.0 + (frame & 1);
				float phaseY = quadrant.y * 2.0 + ((frame & 1) ^ (frame >> 1));
				float2 physicalYZ = floor(float2(phaseX, phaseY) * 0.5) / halfSize;
				float2 scaleOffsetYZ = float2(phaseX, phaseY) / kAlignSize;
				// C# 统一 rnd，按象限偏移，四个象限旋转角不同
				float rnd = frac(_CurrentFrameScaleOffsetNoise.w + quadrant.x * 0.25 + quadrant.y * 0.5);

				float2 normalUV = localUV - (1.5) * _CameraDepthTexture_TexelSize.xy + scaleOffsetYZ * _CameraDepthTexture_TexelSize.xy * kAlignSize;

				float3 viewPos = viewSpacePosAtScreenUV_LRD(localUV, normalUV, physicalYZ, skybox);

				calculateAO = calculateAO && !skybox;
				UNITY_BRANCH
				if (!calculateAO)
				{
					return 1;
				}

				float3 normalWS = SampleSceneNormals(normalUV);
				float3 normalVS = TransformWorldToViewDir(normalWS, true);
				normalVS.z *= -1;

				float stepSize = lerp(_SampleRadius * 1000 / viewPos.z, _SampleRadius * 100, saturate(viewPos.z / 500));
				_AttenRadius = lerp(_AttenRadius, _AttenRadius * viewPos.z, saturate(viewPos.z / (_AO_Params.y * 20)));

				float delta = 2.0 * PI / DIRECTION;

				UNITY_LOOP
				for (int i = 0; i < DIRECTION; ++i)
				{
					float angle = delta * i + (rnd * 2 * PI) % (2 * PI / float(DIRECTION));
					float cosAngle, sinAngle;
					sincos(angle, sinAngle, cosAngle);
					float2 dir = float2(cosAngle, sinAngle);
					float stepSizeIncrenment = stepSize * 0.25;
					float rayPixel = stepSizeIncrenment * (1 + rnd);
					float top = _AngleBias;
					UNITY_LOOP
					for (int j = 0; j < STEPS; ++j)
					{
						float2 stepOffset = round(rayPixel * dir);
						float2 stepUV = stepOffset * _AoTexelSize.xy + normalUV;
						float3 stepViewPos = viewSpacePosAtScreenUV_LRD(stepUV, stepUV, physicalYZ);
						ao += (InRange(stepUV)) ? SimpleAO(viewPos, stepViewPos, normalVS, top, _AttenRadius) : 0;
						rayPixel += stepSizeIncrenment;
					}
				}
				ao /= 1 * DIRECTION;
				ao = 1 - ao;
				float col = pow(ao, _AOStrengh);

				return col;
			}
				
			ENDHLSL
		}

		// 03 AoClampCredential
		Pass
		{
			Name "AoClampCredential"
			ZWrite Off
			ZTest Off
			
			HLSLPROGRAM

			#pragma vertex vert
			#pragma fragment frag

			TEXTURE2D_HALF(_SplitAoRT);		SAMPLER(sampler_Point_Clamp);

			float4 _SplitAoRT_TexelSize;

			HBAOVaryings vert(HBAOAttributes v)
			{
				HBAOVaryings o;
				o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
				o.uv = v.uv;
				return o;
			}

			half frag(HBAOVaryings i) : SV_Target
			{
				float2 uv = i.uv * 0.5;
				half ao = _SplitAoRT.Sample(sampler_Point_Clamp, uv).r * 0.25;
				ao += _SplitAoRT.Sample(sampler_Point_Clamp, uv + float2(0, 0.5)).r * 0.25;
				ao += _SplitAoRT.Sample(sampler_Point_Clamp, uv + float2(0.5, 0)).r * 0.25;
				ao += _SplitAoRT.Sample(sampler_Point_Clamp, uv + float2(0.5, 0.5)).r * 0.25;

				return ao;
			}
			
			ENDHLSL
		}

		// 04 AoCombine
		Pass
		{
			Name "AoCombine"
			ZWrite Off
			ZTest Off

			HLSLPROGRAM

			#pragma vertex vert
			#pragma fragment frag

			TEXTURE2D(_ClampRT);			SAMPLER(sampler_ClampRT);
			TEXTURE2D_HALF(_SplitAoRT);		SAMPLER(sampler_Point_Clamp);
			TEXTURE2D_FLOAT(_LRDTexture);	SAMPLER(sampler_LRDTexture);

			float4 _SplitAoRT_TexelSize;
			float4 _CurrentFrameScaleOffsetNoise;
			float4 _CurrentFramePhsyicalScaleOffsetNoise;
			float4 _LRDTexture_TexelSize;

			HBAOVaryings vert(HBAOAttributes v)
			{
				HBAOVaryings o;
				o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
				o.uv = v.uv;
				return o;
			}

			half Dither(float2 seed, half color)
			{
				float range = 1 - color;
				float noise = InterleavedGradientNoise(seed, _Time.w);
				return max(0, color + lerp(-range, range, noise));
			}

			float4 frag(HBAOVaryings i) : SV_Target
			{
				float kAlignSize = _CurrentFrameScaleOffsetNoise.x;		// 4
				float2 phaseXY = _CurrentFrameScaleOffsetNoise.yz * kAlignSize;		// _CurrentFrameScaleOffsetNoise.yz：0、0.25
				float halfkAlignSize = _CurrentFramePhsyicalScaleOffsetNoise.x;

				float2 index = i.positionCS.xy - 0.5;

				float2 offset = index % kAlignSize;
				
				float2 phsyicalOffset = floor(index / halfkAlignSize + 1e-4) % halfkAlignSize;
				float2 uv = floor(index / kAlignSize) * _SplitAoRT_TexelSize.xy 
					+ phsyicalOffset / halfkAlignSize 
					+ _SplitAoRT_TexelSize.xy * 0.5;

				half col = _SplitAoRT.Sample(sampler_Point_Clamp, uv).r;

				float2 pos0 = phaseXY;
				float2 pos1 = pos0 - float2(2, 0);
				float2 pos2 = pos0 - float2(0, 2);
				float2 pos3 = pos0 - float2(2, 2);

				// 当前像素是否计算
				float2 dist = abs(offset - pos0);
				bool fit = (dist.x + dist.y) < 1e-4;
				dist = abs(offset - pos1);
				fit = fit | (dist.x + dist.y) < 1e-4;
				dist = abs(offset - pos2);
				fit = fit | (dist.x + dist.y) < 1e-4;
				dist = abs(offset - pos3);
				fit = fit | (dist.x + dist.y) < 1e-4;

				bool skybox = false;
				float3 viewPos = viewSpacePosAtScreenUV(i.uv, skybox);
				float4 historyNDC = mul(_PreVP, mul(_InvV, float4(viewPos * float3(1, 1, -1), 1)));
				historyNDC /= historyNDC.w;
				historyNDC.xy = historyNDC.xy * 0.5f + 0.5f;
				half4 previousAO = InRange(historyNDC.xy) ? SAMPLE_TEXTURE2D(_PreviousAoRT, sampler_PreviousAoRT, historyNDC.xy) : 1;
				float diff = abs(previousAO - col);

				half clampAo = SAMPLE_TEXTURE2D(_ClampRT, sampler_ClampRT, i.uv).r;

			#ifndef _HBAO_USE_PREVIOUS_AO
				return fit ? col : clampAo;
			#else
				UNITY_BRANCH
				if (fit)
				{
					return lerp(previousAO, col, (1 - saturate(0.9 - diff)));	// // 历史帧 AO 本帧 AO 差值越大，本帧 AO 权重越打
				}
				else
				{
					float clampStrength = max(_AO_Params.w, 0.01);
					// 历史帧 AO 本帧  clampAO 差值越大， clampAo 权重越大
					previousAO = lerp(previousAO, clampAo, saturate(saturate(abs(previousAO - clampAo) * clampStrength))); 
					return previousAO;
				}
			#endif
			}
			
			ENDHLSL
		}

		// 05 Composite
		Pass
		{
			Name "Composite"
			ZTest Always
			ZWrite Off
			Cull Off

			HLSLPROGRAM

			#include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

			#pragma vertex Vert
			#pragma fragment Frag

			TEXTURE2D(_CustomHBAOTex);	SAMPLER(sampler_CustomHBAOTex);

			half4 Frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				float2 uv = input.texcoord;
				half3 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearRepeat, uv).rgb;
				half ao = SAMPLE_TEXTURE2D(_CustomHBAOTex, sampler_CustomHBAOTex, uv).r;

				return half4(color * ao, 1.0h);
			}
			ENDHLSL
		}

	}
}
