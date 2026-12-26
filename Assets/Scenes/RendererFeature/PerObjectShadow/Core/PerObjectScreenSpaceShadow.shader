Shader "Hidden/PerObjectScreenSpaceShadows"
{
    Properties
    {
        _ColorMask("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags{ "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True"}
        LOD 300

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/UnityInstancing.hlsl"

            #include "PerObjectShadows.hlsl"

            struct a2v
			{
				float3 vertex :POSITION;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct v2f
			{
				float4 positionHCS  :SV_POSITION;
                float3 positionWS   :TEXCOORD0;
                float4 positionSS   :TEXCOORD1;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
				UNITY_DEFINE_INSTANCED_PROP(float4x4, _PerObjectWorldToShadow)
                UNITY_DEFINE_INSTANCED_PROP(float4, _PerObjectUVScaleOffset)
			UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)
            float4 _PerObjectShadowScaledScreenParams;

            // 对数深度还原为原始深度
            float RestoreStandardDepth(float LogDepth)
            {
                float C = 0.01;
                float far = _ProjectionParams.z;
                const float logFarC = log(far * C + 1.0);
                float linearW = (exp(LogDepth * logFarC) - 1.0) / C;
                // w = 1.0 / (_ZBufferParams.z * d + _ZBufferParams.w)
                float standardDepth = (1.0 / linearW - _ZBufferParams.w) / _ZBufferParams.z;

                return standardDepth;
            }

            v2f vert(a2v v)
			{
				v2f o;

				UNITY_SETUP_INSTANCE_ID(v);
				UNITY_TRANSFER_INSTANCE_ID(v, o);

				o.positionHCS = TransformObjectToHClip(v.vertex);
                o.positionSS = ComputeScreenPos(o.positionHCS);
                o.positionWS = TransformObjectToWorld(v.vertex);

				return o;
			}

            half4 frag(v2f i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 screenUV = i.positionSS.xy / i.positionSS.w;
                TransformScreenUV(screenUV);

                float depth = SampleSceneDepth(screenUV).x;
                #ifdef SHADER_API_GLES3
                    depth = RestoreStandardDepth(depth);
	            #endif
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif

                float3 positionWS = ComputeWorldSpacePosition(screenUV, depth, UNITY_MATRIX_I_VP);

                // Clip: ShadowFrustum HClip Sapce cull
                float3 positionSHCS = TransformWorldToObject(positionWS);
                positionSHCS = positionSHCS * float3(1.0, -1.0, 1.0);

                float clipValue = 1.0 - Max3(abs(positionSHCS).x, abs(positionSHCS).y, abs(positionSHCS).z);
                clip(clipValue);
                
                // Prepare Instance Values
                float4x4 worldToShadowMatrix = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _PerObjectWorldToShadow);
                float4 uvScaleOffset = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _PerObjectUVScaleOffset);

                float4 shadowCoord = TransformWorldToPerObjectShadowCoord(positionWS, worldToShadowMatrix);

                float attenuation = SamplePerObjectShadowmap(_PerObjectShadowmapTexture, sampler_LinearClampCompare, shadowCoord, 1.0);

                return half4(attenuation.xxx, 1);
            
            }
        ENDHLSL

        Pass
        {
            ZTest Greater
            ZWrite Off
            Cull Front

            Blend One Zero
            BlendOp Min

            ColorMask [_ColorMask]

            HLSLPROGRAM

            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing

            #pragma vertex vert
            #pragma fragment frag

            ENDHLSL
        }
    }
}
