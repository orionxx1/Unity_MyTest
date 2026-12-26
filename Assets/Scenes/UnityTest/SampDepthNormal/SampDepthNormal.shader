Shader "Hidden/Custom/SampDepthNormalRendererFeature"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZTest Always
        ZWrite Off
        Cull Off

        Pass
        {
            Name "SampDepthNormal"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Macros.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_CameraOpaqueTexture);	SAMPLER(sampler_CameraOpaqueTexture);
            SAMPLER(sampler_BlitTexture);

            CBUFFER_START(UnityPerMaterial)
            CBUFFER_END

            // 获取线性深度_正交
            float LinearEyeDepth_ortho(float rawDepth)
            {
                float nearPlane = _ProjectionParams.y;
                float farPlane  = _ProjectionParams.z;

                #if UNITY_REVERSED_Z
                    float orthoLinearDepth = lerp(farPlane, nearPlane, rawDepth);
                #else
                    float orthoLinearDepth = lerp(nearPlane, farPlane, rawDepth);
                #endif

                return orthoLinearDepth;
            }

            // 获取正交的 0-1 归一化线性深度
            float Linear01Depth_ortho(float rawDepth)
            {
                float eyeDepth = LinearEyeDepth_ortho(rawDepth);
                // 映射到 0-1 空间：(depth - near) / (far - near)
                return (eyeDepth - _ProjectionParams.y) / (_ProjectionParams.z - _ProjectionParams.y);
            }
            float Linear01Depth_ortho(float orthoLinearDepth, int useLinearDepth)
            {
                return (orthoLinearDepth - _ProjectionParams.y) / (_ProjectionParams.z - _ProjectionParams.y);
            }

            // 获取观察空间位置_正交
            float3 ComputeViewSpacePosition_ortho(float2 uv, float rawDepth)
            {
                float orthoLinearDepth = LinearEyeDepth_ortho(rawDepth);

                float2 ndc = uv * 2.0 - 1.0;
                // X 和 Y 直接用 NDC 乘以正交相机的宽高即可，不要乘深度
                float viewX = ndc.x * unity_OrthoParams.x;
                float viewY = ndc.y * unity_OrthoParams.y;

                // 左手系正交坐标
                float3 orthoPosVS = float3(viewX, viewY, orthoLinearDepth);
                
                return orthoPosVS;
            }
            float3 ComputeViewSpacePosition_ortho(float2 uv, float orthoLinearDepth, int useLinearDepth)
            {
                float2 ndc = uv * 2.0 - 1.0;
                // X 和 Y 直接用 NDC 乘以正交相机的宽高即可，不要乘深度
                float viewX = ndc.x * unity_OrthoParams.x;
                float viewY = ndc.y * unity_OrthoParams.y;

                // 左手系正交坐标
                float3 orthoPosVS = float3(viewX, viewY, orthoLinearDepth);
                
                return orthoPosVS;
            }


            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);

                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv);

                float3 normalWS = SampleSceneNormals(uv);
                float3 normalVS = TransformWorldToViewDir(normalWS, true);

                float rawDepth = SampleSceneDepth(uv).x;
                float linearDepth = LinearEyeDepth(rawDepth, _ZBufferParams);               // 不适用正交相机
                float linearDepthNoramlized = Linear01Depth(rawDepth, _ZBufferParams);      // 不适用正交相机

                float3 posWS = ComputeWorldSpacePosition(uv, rawDepth, unity_MatrixInvVP);
                float3 posVS = ComputeViewSpacePosition(uv, rawDepth, unity_MatrixInvP);

                // 正交相机 手动构建
                float orthoLinearDepth = LinearEyeDepth_ortho(rawDepth);
                float orthoLinearDepthNoramlized = Linear01Depth_ortho(rawDepth);
                float3 orthoPosVS = ComputeViewSpacePosition_ortho(uv, orthoLinearDepth);

                color.rgb = linearDepthNoramlized;

                return color;
            }
            ENDHLSL
        }
    }
}
