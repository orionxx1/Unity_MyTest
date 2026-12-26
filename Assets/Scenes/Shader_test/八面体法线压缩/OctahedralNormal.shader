Shader "Custom/OctahedralNormal"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor]   _BaseColor("Color", Color) = (1, 1, 1, 1)

        [Normal] _NormalMap("Normal Map", 2D) = "bump" {}
        _NormalScale("Normal Scale", Range(0, 2)) = 1.0

        _AMRMap("AMR (R=AO G=Metallic B=Roughness)", 2D) = "white" {}
        _Metallic("Metallic", Range(0, 1)) = 0.0
        _MetallicMax("MetallicMax", Range(0, 1)) = 0.0
        _Smoothness("Smoothness", Range(0, 1)) = 0.5
        _SmoothnessMax("SmoothnessMax", Range(0, 1)) = 0.5
        _OcclusionStrength("Occlusion Strength", Range(0, 1)) = 1.0

        [HDR] _EmissionColor("Emission", Color) = (0, 0, 0, 0)
        _EmissionMap("Emission Map", 2D) = "white" {}

        _OutlineWidth("OutlineWidth", Range(0, 5)) = 0.5

        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        [Header(Surface Options)]
        [Enum(Opaque, 0, Transparent, 1)] _Surface("Surface Type", Float) = 0
        [Enum(Alpha, 0, Premultiply, 1, Additive, 2, Multiply, 3)] _Blend("Blend Mode", Float) = 0
        [ToggleUI] _AlphaClip("Alpha Clip", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        [ToggleUI] _PreserveSpecular("Preserve Specular", Float) = 1

        // 以下由 MuBan_PBRShaderGUI 根据 Surface Options 自动写入，勿手动改
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ShaderVariablesFunctions.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _NormalMap_ST;
            float4 _AMRMap_ST;
            half4  _BaseColor;
            half4  _EmissionColor;
            half   _NormalScale;
            half   _Metallic;
            half   _MetallicMax;
            half   _Smoothness;
            half   _SmoothnessMax;
            half   _OcclusionStrength;
            half   _Cutoff;
            half   _Surface;
            half _OutlineWidth;
        CBUFFER_END

        TEXTURE2D(_NormalMap);   SAMPLER(sampler_NormalMap);
        TEXTURE2D(_AMRMap);      SAMPLER(sampler_AMRMap);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float4 tangentOS  : TANGENT;
            float2 uv         : TEXCOORD0;
            float2 uv_normal  : TEXCOORD1; // 存储了平滑法线的 UV (Blender 导出的层)
            float2 lightmapUV : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS  : SV_POSITION;
            float2 uv          : TEXCOORD0;
            float3 positionWS  : TEXCOORD1;
            half3  normalWS    : TEXCOORD2;
            half4  tangentWS   : TEXCOORD3;
            DECLARE_LIGHTMAP_OR_SH(lightmapUV, vertexSH, 4);
            float4 shadowCoord : TEXCOORD5;
            half   fogFactor   : TEXCOORD6;
            half3  normalOS    : TEXCOORD7;
            half2  uv_normal   : TEXCOORD8;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };


        float3 DecodeOctahedralNormal(float2 uv)
        {
            float2 p = uv * 2.0 - 1.0;
            float z = 1.0 - abs(p.x) - abs(p.y);
            float2 signP = sign(p);
            signP.x = p.x >= 0.0 ? 1.0 : -1.0;
            signP.y = p.y >= 0.0 ? 1.0 : -1.0;
            float2 final_p = p + signP * min(z, 0.0);
            return normalize(float3(final_p.x, final_p.y, z));
        }

        void InitializeSurfaceData(float2 uv, out SurfaceData outSurfaceData)
        {
            outSurfaceData = (SurfaceData)0;

            half4 albedoAlpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
            outSurfaceData.albedo = albedoAlpha.rgb;
            outSurfaceData.alpha = AlphaDiscard(albedoAlpha.a, _Cutoff);

            half3 amr = SAMPLE_TEXTURE2D(_AMRMap, sampler_AMRMap, uv).rgb;
            outSurfaceData.occlusion = LerpWhiteTo(amr.r, _OcclusionStrength);
            outSurfaceData.metallic = lerp(_MetallicMax, amr.g, _Metallic);
            outSurfaceData.smoothness = lerp(_SmoothnessMax, 1.0h - amr.b, _Smoothness);

        #ifdef _NORMALMAP
            outSurfaceData.normalTS = SampleNormal(uv, TEXTURE2D_ARGS(_NormalMap, sampler_NormalMap), _NormalScale);
        #else
            outSurfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);
        #endif

        #ifdef _EMISSION
            half3 emissionTex = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb;
            outSurfaceData.emission = emissionTex * _EmissionColor.rgb;
        #else
            outSurfaceData.emission = 0.0h;
        #endif

            outSurfaceData.specular = 0.0h;
            outSurfaceData.clearCoatMask = 0.0h;
            outSurfaceData.clearCoatSmoothness = 0.0h;
        }

        void InitializeInputData(Varyings input, half3 normalTS, out InputData outInputData)
        {
            outInputData = (InputData)0;
            outInputData.positionWS = input.positionWS;

            half3 bitangent = cross(input.normalWS, input.tangentWS.xyz) * input.tangentWS.w;
            half3 normalWS = TransformTangentToWorld(normalTS, half3x3(input.tangentWS.xyz, bitangent, input.normalWS));
            outInputData.normalWS = NormalizeNormalPerPixel(normalWS);
            outInputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

        #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
            outInputData.shadowCoord = input.shadowCoord;
        #else
            outInputData.shadowCoord = float4(0.0, 0.0, 0.0, 0.0);
        #endif

            outInputData.fogCoord = input.fogFactor;
            outInputData.bakedGI = SAMPLE_GI(input.lightmapUV, input.vertexSH, outInputData.normalWS);
            outInputData.shadowMask = SAMPLE_SHADOWMASK(input.lightmapUV);
            outInputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
        }

        Varyings LitVert(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

            float3 smoothNormal = DecodeOctahedralNormal(input.uv_normal);
            smoothNormal = float3(-smoothNormal.x, smoothNormal.y, smoothNormal.z); 
            input.positionOS.xyz = input.positionOS.xyz + (smoothNormal * _OutlineWidth);
            output.normalOS = input.normalOS;
            output.normalOS = smoothNormal;

            VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
            VertexNormalInputs   nrmInputs = GetVertexNormalInputs(output.normalOS, input.tangentOS);

            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.positionWS = posInputs.positionWS;
            output.positionCS = posInputs.positionCS;
            output.normalWS = nrmInputs.normalWS;
            output.tangentWS = half4(nrmInputs.tangentWS, input.tangentOS.w);

            OUTPUT_LIGHTMAP_UV(input.lightmapUV, unity_LightmapST, output.lightmapUV);
            OUTPUT_SH(output.normalWS, output.vertexSH);

            output.shadowCoord = GetShadowCoord(posInputs);
            output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);

            output.uv_normal = input.uv_normal;

            return output;
        }

        half4 ForwardLightingPBR(InputData inputData, SurfaceData surfaceData)
        {
            BRDFData brdfData;
            InitializeBRDFData(surfaceData, brdfData);

            half4 shadowMask = CalculateShadowMask(inputData);
            AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(inputData, surfaceData);
            Light mainLight = GetMainLight(inputData, shadowMask, aoFactor);

            MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI);

            LightingData lightingData = CreateLightingData(inputData, surfaceData);

            lightingData.giColor = GlobalIllumination(brdfData, inputData.bakedGI,
                aoFactor.indirectAmbientOcclusion,inputData.positionWS,
                inputData.normalWS,
                inputData.viewDirectionWS);

            lightingData.mainLightColor = LightingPhysicallyBased(brdfData, mainLight,
                inputData.normalWS,inputData.viewDirectionWS);

        #if defined(_ADDITIONAL_LIGHTS)
            uint pixelLightCount = GetAdditionalLightsCount();
            LIGHT_LOOP_BEGIN(pixelLightCount)
                Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor);
                lightingData.additionalLightsColor += LightingPhysicallyBased(
                    brdfData,
                    light,
                    inputData.normalWS,
                    inputData.viewDirectionWS);
            LIGHT_LOOP_END
        #endif

            half4 color = CalculateFinalColor(lightingData, surfaceData.alpha);
            color.rgb = MixFog(color.rgb, inputData.fogCoord);
            return color;
        }

        half4 FinalizeForwardColor(half4 color)
        {
            color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent(_Surface));

        #ifdef _ALPHAMODULATE_ON
            color.rgb = lerp(half3(1.0h, 1.0h, 1.0h), color.rgb, color.a);
        #endif

            return color;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitVert
            #pragma fragment ForwardFrag

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _EMISSION
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _ALPHAPREMULTIPLY_ON _ALPHAMODULATE_ON

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 ForwardFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                //return float4(input.normalOS, 1);

                SurfaceData surfaceData;
                InitializeSurfaceData(input.uv, surfaceData);

                InputData inputData;
                InitializeInputData(input, surfaceData.normalTS, inputData);

                half3 cololr = 0;
                half alpha = 1;

                cololr.rg = input.uv_normal*2-1;

                return half4(cololr, alpha);

                return FinalizeForwardColor(ForwardLightingPBR(inputData, surfaceData));
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            Cull[_Cull]
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4 GetShadowPositionHClip(ShadowAttributes input)
            {
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return positionCS;
            }

            ShadowVaryings ShadowPassVertex(ShadowAttributes input)
            {
                ShadowVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.positionCS = GetShadowPositionHClip(input);
                return output;
            }

            half4 ShadowPassFragment(ShadowVaryings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            #ifdef _ALPHATEST_ON
                half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a;
                AlphaDiscard(alpha, _Cutoff);
            #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "GBuffer"
            Tags { "LightMode" = "UniversalGBuffer" }

            ZWrite[_ZWrite]
            Cull[_Cull]
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma exclude_renderers gles3 glcore

            #pragma vertex LitVert
            #pragma fragment GBufferFrag

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _EMISSION
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityGBuffer.hlsl"

            FragmentOutput GBufferFrag(Varyings input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                SurfaceData surfaceData;
                InitializeSurfaceData(input.uv, surfaceData);

            #if defined(_SURFACE_TYPE_TRANSPARENT) && !defined(_ALPHATEST_ON)
                discard;
            #endif

                InputData inputData;
                InitializeInputData(input, surfaceData.normalTS, inputData);

                BRDFData brdfData;
                InitializeBRDFData(
                    surfaceData.albedo,
                    surfaceData.metallic,
                    surfaceData.specular,
                    surfaceData.smoothness,
                    surfaceData.alpha,
                    brdfData);

                Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
                MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI, inputData.shadowMask);

                half3 baked = GlobalIllumination(
                    brdfData,
                    inputData.bakedGI,
                    surfaceData.occlusion,
                    inputData.positionWS,
                    inputData.normalWS,
                    inputData.viewDirectionWS);

                return BRDFDataToGbuffer(
                    brdfData,
                    inputData,
                    surfaceData.smoothness,
                    surfaceData.emission + baked,
                    surfaceData.occlusion);
            }
            ENDHLSL
        }
    }

    //CustomEditor "MuBan_PBRShaderGUI"
    FallBack Off
}
