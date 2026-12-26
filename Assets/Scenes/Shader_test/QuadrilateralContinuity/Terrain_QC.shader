Shader "E3D/Ground/Terrain_QC"
{
	Properties
	{
		_Splat1("Splat1", 2D) = "white" {}
		_Splat1N("Splat1-N", 2D) = "white" {}

		_Metallic("Metallic", Range( 0 , 1)) = 0.1
		_Smooth1("Smooth1", Range( 0 , 2)) = 1

		_Noise("Noise", 2D) = "white" {}
		_NFactor("NFactor", float) = 1
		_edge("edge", float) = 3

		[Toggle]_Debug("Debug", int) = 0
	}

	SubShader
	{
		LOD 0

		Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
		Cull Back
		AlphaToMask Off

		// GBuffer
        Pass
        {
            
            Name "GBuffer"
            Tags
            {
                "LightMode" = "UniversalGBuffer"
            }

            // Render State Commands
			Blend One Zero, One Zero
			ZWrite On
			ZTest LEqual
			Offset 0 , 0
			ColorMask RGBA

            HLSLPROGRAM
            #pragma target 4.5

            // Shader Stages
            #pragma vertex GBufferPassVertex
            #pragma fragment GBufferPassFragment

			#define _NORMAL_DROPOFF_TS 1
			#pragma multi_compile_instancing
			#pragma multi_compile _ LOD_FADE_CROSSFADE
			#pragma multi_compile_fog
			#define ASE_FOG 1
			#define _NORMALMAP 1
			#define ASE_SRP_VERSION 70108

			#pragma prefer_hlslcc gles
			#pragma exclude_renderers d3d11_9x

			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS
			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
			#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
			#pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
			#pragma multi_compile _ _SHADOWS_SOFT
			#pragma multi_compile _ _MIXED_LIGHTING_SUBTRACTIVE
			
			#pragma multi_compile _ DIRLIGHTMAP_COMBINED
			#pragma multi_compile _ LIGHTMAP_ON
			#pragma multi_compile _ _BattleControll
           
			#define SHADERPASS_FORWARD

			#pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // Includes
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
			#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
			#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/UnityInstancing.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ShaderGraphFunctions.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityGBuffer.hlsl"

			CBUFFER_START(UnityPerMaterial)
				float4 _Splat1_ST;
				float4 _Splat1N_ST;
				float4 _Noise_ST;
				half _Metallic;
				half _Smooth1;
				half _NFactor;
				half _edge;
				int _Debug;
			CBUFFER_END

            TEXTURE2D(_Splat1);
			SAMPLER(sampler_Splat1);
			TEXTURE2D(_Splat1N);
			SAMPLER(sampler_Splat1N);
			TEXTURE2D(_Noise);
			SAMPLER(sampler_Noise);

			struct VertexInput
			{
				float4 vertex : POSITION;
				float3 ase_normal : NORMAL;
				float4 ase_tangent : TANGENT;
				float4 texcoord1 : TEXCOORD1;
				float4 ase_texcoord : TEXCOORD0;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct VertexOutput
			{
				float4 clipPos : SV_POSITION;
				float4 lightmapUVOrVertexSH : TEXCOORD0;
				half4 fogFactorAndVertexLight : TEXCOORD1;
				#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
					float4 shadowCoord : TEXCOORD2;
				#endif
				float4 tSpace0 : TEXCOORD3;
				float4 tSpace1 : TEXCOORD4;
				float4 tSpace2 : TEXCOORD5;
				float4 ase_texcoord7 : TEXCOORD7;
				UNITY_VERTEX_INPUT_INSTANCE_ID
				UNITY_VERTEX_OUTPUT_STEREO
			};

			VertexOutput VertexFunction( VertexInput v  )
			{
				VertexOutput o = (VertexOutput)0;
				UNITY_SETUP_INSTANCE_ID(v);
				UNITY_TRANSFER_INSTANCE_ID(v, o);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

				o.ase_texcoord7.xy = v.ase_texcoord.xy;
				
				o.ase_texcoord7.zw = 0;
				#ifdef ASE_ABSOLUTE_VERTEX_POS
					float3 defaultVertexValue = v.vertex.xyz;
				#else
					float3 defaultVertexValue = float3(0, 0, 0);
				#endif
				float3 vertexValue = defaultVertexValue;
				#ifdef ASE_ABSOLUTE_VERTEX_POS
					v.vertex.xyz = vertexValue;
				#else
					v.vertex.xyz += vertexValue;
				#endif
				v.ase_normal = v.ase_normal;

				float3 positionWS = TransformObjectToWorld( v.vertex.xyz );
				float3 positionVS = TransformWorldToView( positionWS );
				float4 positionCS = TransformWorldToHClip( positionWS );

				#ifdef SHADER_API_GLES3
                    float C = 0.01;
                    float far = _ProjectionParams.z;
                    float FC = 1.0 / log(far * C + 1.0);
                    float logz = log(positionCS.w * C + 1.0) * FC;
                    positionCS.z = (2.0 * logz - 1.0) * positionCS.w;
                #endif

				VertexNormalInputs normalInput = GetVertexNormalInputs( v.ase_normal, v.ase_tangent );

				o.tSpace0 = float4( normalInput.normalWS, positionWS.x);
				o.tSpace1 = float4( normalInput.tangentWS, positionWS.y);
				o.tSpace2 = float4( normalInput.bitangentWS, positionWS.z);

				OUTPUT_LIGHTMAP_UV( v.texcoord1, unity_LightmapST, o.lightmapUVOrVertexSH.xy );
				OUTPUT_SH( normalInput.normalWS.xyz, o.lightmapUVOrVertexSH.xyz );

				half3 vertexLight = VertexLighting( positionWS, normalInput.normalWS );
				#ifdef ASE_FOG
					half fogFactor = ComputeFogFactor( positionCS.z );
				#else
					half fogFactor = 0;
				#endif
				o.fogFactorAndVertexLight = half4(fogFactor, vertexLight);
				
				#if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
					VertexPositionInputs vertexInput = (VertexPositionInputs)0;
					vertexInput.positionWS = positionWS;
					vertexInput.positionCS = positionCS;
					o.shadowCoord = GetShadowCoord( vertexInput );
				#endif
				
				o.clipPos = positionCS;
				return o;
			}

			VertexOutput GBufferPassVertex ( VertexInput v )
			{
				return VertexFunction( v );
			}

			float ping_pong(float Value, float Scale)
			{
				float divisor = max(Scale, 0.00001);
    
				float modVal = fmod(Value, divisor * 2);
    
				return  (divisor - abs(divisor - modVal));
			}

            FragmentOutput GBufferPassFragment(VertexOutput IN)
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

				float3 WorldNormal = normalize( IN.tSpace0.xyz );
				float3 WorldTangent = IN.tSpace1.xyz;
				float3 WorldBiTangent = IN.tSpace2.xyz;
				float3 WorldPosition = float3(IN.tSpace0.w,IN.tSpace1.w,IN.tSpace2.w);
				float3 WorldViewDirection = _WorldSpaceCameraPos.xyz  - WorldPosition;
				WorldViewDirection = SafeNormalize( WorldViewDirection );
				float2 uv = IN.ase_texcoord7.xy;

				float k = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, uv * _Noise_ST.xy + _Noise_ST.zw).r;
				float index = k * 8;
				float i = floor(index);
				float f = frac(k * 4);

				float2 offa = sin(float2(3.0, 7.0) * (i + 0)) * _NFactor;
                //float2 offb = sin(float2(3.0, 7.0) * (i + 1)) * _UV2S;

				float2 dx = ddx(uv);
				float2 dy = ddy(uv);

				float2 uv_Splat1  = uv * _Splat1_ST.xy + _Splat1_ST.zw;
				float2 uv_Splat1N = uv * _Splat1N_ST.xy + _Splat1N_ST.zw;
				float2 uv_Splat2  = uv_Splat1;
				float2 uv_Splat2N = uv_Splat1N;
				uv_Splat1  += offa;
				uv_Splat1N += offa;

				float3 colorA  = _Splat1.SampleGrad( sampler_Splat1, uv_Splat1, dx, dy).rgb;
				float3 normalA = _Splat1N.SampleGrad( sampler_Splat1N, uv_Splat1N, dx, dy).rgb;
				float3 colorB  = _Splat1.SampleGrad( sampler_Splat1, uv_Splat2, dx, dy).rgb;
				float3 normalB = _Splat1N.SampleGrad( sampler_Splat1N, uv_Splat2N, dx, dy).rgb;

				float tempA = step(f, 0.5);
				float tempB = saturate(ping_pong(index, 0.5) * _edge);
				float blendFactor = saturate(min(tempA, tempB));

				float3 albedo = lerp(colorB, colorA, blendFactor);
				float3 Normal = lerp(normalB, normalA, blendFactor);

				float3 emission = 0;
				float3 specular = 0.5;
				float metallic = _Metallic;
				float smoothness = _Smooth1;
				float Occlusion = 1;
				float alpha = 1;

                BRDFData brdfData;
                InitializeBRDFData(albedo, metallic, specular, smoothness, alpha, brdfData);

                InputData inputData;	
                inputData = (InputData)0;
                inputData.positionCS = IN.clipPos;

				#if _NORMAL_DROPOFF_TS
					inputData.normalWS = TransformTangentToWorld(Normal, half3x3( WorldTangent, WorldBiTangent, WorldNormal ));
				#elif _NORMAL_DROPOFF_OS
					inputData.normalWS = TransformObjectToWorldNormal(Normal);
				#elif _NORMAL_DROPOFF_WS
					inputData.normalWS = Normal;
				#endif
				inputData.normalWS = NormalizeNormalPerPixel(inputData.normalWS);

                inputData.shadowMask = 1;

                #ifdef _ENABLE_SPARSE_OCTREE_GI
					half3 bakedGI = half3(0.0f,0.0f,0.0f);
                #else
					half3 bakedGI = SampleSH(WorldNormal);
                #endif

                half3 color = GlobalIllumination(brdfData, bakedGI, Occlusion, WorldPosition, WorldNormal, WorldViewDirection);
				
                if (_Debug > 0)
                { 
                    brdfData.albedo = blendFactor;
                }

				return BRDFDataToGbuffer(brdfData, inputData, smoothness, emission + color, Occlusion);
            }


            ENDHLSL
        }
	}
	CustomEditor "ASEMaterialInspector"
}
