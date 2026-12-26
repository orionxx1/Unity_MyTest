Shader "Hidden/Custom/TeleportTransitionFullscreen"
{
    Properties
    {
        [HideInInspector] _BlitTexture("Blit Texture", 2D) = "white" {}
        _FrozenTex("Frozen Frame", 2D) = "black" {}
        _DistortScale("扭曲缩放(淡出)", Range(0, 1)) = 1
        _Reveal("露出实时画面", Range(0, 1)) = 0
        _TransitionTime("转场局部时间", Float) = 0
        _ttParams1("数据集", Vector) = (1,2,10,0)
        _ttParams2("数据集", Vector) = (0,2,2,0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "TeleportTransitionComposite"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_FrozenTex);
            SAMPLER(sampler_FrozenTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _ttParams1;       // _speed、_distortPow、_distortIntensity、0
                float4 _ttParams2;      // _TransitionTime、_Reveal、_DistortScale、0
            CBUFFER_END

            #define SQRT5 0.7071
            #define SQRT5RECIPROCAL 1.4142

            float2 UVrotate(float2 uv, float2 center, float rotationAngle)
            {
                uv -= center;
                float sinAngle = sin(rotationAngle);
                float cosAngle = cos(rotationAngle);
                float2 rotatedUV;
                rotatedUV.x = uv.x * cosAngle - uv.y * sinAngle;
                rotatedUV.y = uv.x * sinAngle + uv.y * cosAngle;
                return rotatedUV + center;
            }

            half4 SampleDistortedFrozen(float2 uv, half distortScale)
            {
                float time = _ttParams2.x * _ttParams1.x;
                float p1 = frac(time);
                float p2 = frac(time + 0.5);
                float blendFactor = abs(p1 * 2.0 - 1.0);

                blendFactor = lerp(0, blendFactor, saturate(time));

                float distortFactor = SQRT5 - distance(uv - 0.5, float3(0, 0, 0));
                distortFactor = pow(distortFactor * SQRT5RECIPROCAL, _ttParams1.y) * _ttParams1.z * distortScale;

                half distort1 = distortFactor * p1;
                half distort2 = distortFactor * p2;

                float2 center = float2(0.5, 0.5);
                float2 flowMapUV1 = UVrotate(uv, center, distort1);
                float2 flowMapUV2 = UVrotate(uv, center, distort2);

                half4 color1 = SAMPLE_TEXTURE2D(_FrozenTex, sampler_FrozenTex, flowMapUV1);
                half4 color2 = SAMPLE_TEXTURE2D(_FrozenTex, sampler_FrozenTex, flowMapUV2);
                return lerp(color1, color2, blendFactor);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                half4 frozen = SampleDistortedFrozen(uv, _ttParams2.y);
                half4 live = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                return lerp(frozen, live, _ttParams2.z);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
