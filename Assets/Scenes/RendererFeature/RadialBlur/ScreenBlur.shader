Shader "Hidden/Custom/ScreenBlurRendererFeature"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZTest Always
        ZWrite Off
        Cull Off

        // 径向模糊
        Pass
        {
            Name "RadialBlurDownsample"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            SAMPLER(sampler_BlitTexture);

            CBUFFER_START(UnityPerMaterial)
                int _Level;
                float _Distance;
                float2 _BlurDirection;
            CBUFFER_END

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                float2 dir = normalize(_BlurDirection);
                if (all(abs(dir) < 1e-5))
                {
                    dir = float2(1.0, 0.0);
                }

                int level = min(_Level, 16);
                half4 sum = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv);
                int sampleCount = 1;

                UNITY_UNROLL
                for (int j = 1; j < level; j++)
                {
                    float2 offset = dir * (_Distance * j);
                    sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, saturate(uv + offset));
                    sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, saturate(uv - offset));
                    sampleCount += 2;
                }

                sum /= sampleCount;
                return sum;
            }
            ENDHLSL
        }

        // 高斯模糊
        Pass
        {
            Name "GaussianBlur1D"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragGaussian1D
            #pragma multi_compile_local _ KERNEL_5X5 KERNEL_7X7

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            SAMPLER(sampler_BlitTexture);

            // _BlurDirection 由 CommandBuffer.SetGlobalVector 按顺序驱动
            // 必须放在 UnityPerMaterial 外，否则会走材质绑定被 Pass 间相同值覆盖
            float2 _BlurDirection;

            CBUFFER_START(UnityPerMaterial)
                float _Distance;
                float4 _BlitTexture_TexelSize;
            CBUFFER_END

        #if defined(KERNEL_7X7)
            static const int  GAUSSIAN_RADIUS = 3;
            static const half GAUSSIAN_WEIGHTS[7] = { 1.0h, 6.0h, 15.0h, 20.0h, 15.0h, 6.0h, 1.0h };
            static const half GAUSSIAN_INV_SUM   = 1.0h / 64.0h;
        #elif defined(KERNEL_5X5)
            static const int  GAUSSIAN_RADIUS = 2;
            static const half GAUSSIAN_WEIGHTS[5] = { 1.0h, 4.0h, 6.0h, 4.0h, 1.0h };
            static const half GAUSSIAN_INV_SUM   = 1.0h / 16.0h;
        #else
            static const int  GAUSSIAN_RADIUS = 1;
            static const half GAUSSIAN_WEIGHTS[3] = { 1.0h, 2.0h, 1.0h };
            static const half GAUSSIAN_INV_SUM   = 1.0h / 4.0h;
        #endif

            half4 FragGaussian1D(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv     = UnityStereoTransformScreenSpaceTex(input.texcoord);
                float2 stepUV = _BlurDirection * _Distance;

                half4 sum = 0;
                UNITY_UNROLL
                for (int i = -GAUSSIAN_RADIUS; i <= GAUSSIAN_RADIUS; ++i)
                {
                    half wt = GAUSSIAN_WEIGHTS[i + GAUSSIAN_RADIUS];
                    sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture,
                                              uv + stepUV * i) * wt;
                }
                return sum * GAUSSIAN_INV_SUM;
            }
            ENDHLSL
        }

        // 混合
        Pass
        {
            Name "ScreenBlurComposite"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ScreenBlurComposite
            #pragma shader_feature_local_fragment _ DEBUG_MASK_VIEW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            SAMPLER(sampler_BlitTexture);
            TEXTURE2D_X(_RadialBlurLowTex);
            SAMPLER(sampler_RadialBlurLowTex);

            CBUFFER_START(UnityPerMaterial)
                //float4 _Center;
                float  _Intensity;
                float  _mode;
                float  _smoothstepL;
                float  _smoothstepH;
                float  _rotationAngle;
            CBUFFER_END


            // 辅助函数: 旋转UV
			float2 UVrotate(float2 uv, float rotationAngle)
			{
			    float2 center = float2(0.5, 0.5);
			    uv -= center;
			    
			    float sinAngle = sin(rotationAngle);
			    float cosAngle = cos(rotationAngle);
			    
			    float2 rotatedUV;
			    rotatedUV.x = uv.x * cosAngle - uv.y * sinAngle;
			    rotatedUV.y = uv.x * sinAngle + uv.y * cosAngle;
			    
			    return rotatedUV + center;
			}

            half4 ScreenBlurComposite(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);

                half4 original = SAMPLE_TEXTURE2D_X(_BlitTexture,      sampler_BlitTexture,      uv);
                half4 blurred  = SAMPLE_TEXTURE2D_X(_RadialBlurLowTex, sampler_RadialBlurLowTex, uv);

                half mask = _Intensity;
                if (_mode > 0.5)
                {
                    //mask *= distance(input.texcoord, _Center.xy);
                    float2 maskUV = UVrotate(uv, _rotationAngle);
                    mask *= abs(maskUV - 0.5);
                    mask  = saturate(mask * 2.0);
                    mask  = smoothstep(_smoothstepL, _smoothstepH, mask);
                }

                #if defined(DEBUG_MASK_VIEW)
                    return half4(mask * 0.5 + original.rgb * 0.5, 1.0h);
                #endif

                half4 result = original;
                result.rgb = lerp(original.rgb, blurred.rgb, mask);
                return result;
            }
            ENDHLSL
        }

        // 景深(去光晕)：CoC 预乘 + 变半径 + 邻居拒绝
        Pass
        {
            Name "DofCoCBlur1D"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDofCoCBlur1D
            #pragma multi_compile_local _ KERNEL_5X5 KERNEL_7X7

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            SAMPLER(sampler_BlitTexture);

            float2 _BlurDirection;

            CBUFFER_START(UnityPerMaterial)
                float _Distance;
                float _FocusDistance;
                float _FocusRange;
                float _FocusFalloff;
                float _BlurNear;
                float _BlurFar;
            CBUFFER_END

        #if defined(KERNEL_7X7)
            static const int  GAUSSIAN_RADIUS = 3;
            static const half GAUSSIAN_WEIGHTS[7] = { 1.0h, 6.0h, 15.0h, 20.0h, 15.0h, 6.0h, 1.0h };
        #elif defined(KERNEL_5X5)
            static const int  GAUSSIAN_RADIUS = 2;
            static const half GAUSSIAN_WEIGHTS[5] = { 1.0h, 4.0h, 6.0h, 4.0h, 1.0h };
        #else
            static const int  GAUSSIAN_RADIUS = 1;
            static const half GAUSSIAN_WEIGHTS[3] = { 1.0h, 2.0h, 1.0h };
        #endif

            half ComputeDofMask(float2 uv)
            {
                float rawDepth    = SAMPLE_TEXTURE2D_X(_CameraDepthTexture, sampler_CameraDepthTexture, uv).r;
                float linearDepth = LinearEyeDepth(rawDepth, _ZBufferParams);

                float nearBound = _FocusDistance - _FocusRange;
                float farBound  = _FocusDistance + _FocusRange;
                float falloff   = max(_FocusFalloff, 1e-4);

                half nearCoc = _BlurNear > 0.5h
                    ? saturate((nearBound - linearDepth) / falloff)
                    : 0.0h;
                half farCoc = _BlurFar > 0.5h
                    ? saturate((linearDepth - farBound) / falloff)
                    : 0.0h;

                return max(nearCoc, farCoc);
            }

            half4 FragDofCoCBlur1D(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv   = UnityStereoTransformScreenSpaceTex(input.texcoord);
                half coc0   = ComputeDofMask(uv);
                half3 centerColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv).rgb;

                // 焦内半径为 0，只保留中心采样，避免清晰物体被糊出去
                float2 stepUV = _BlurDirection * _Distance * coc0;

                half4 sum = 0;
                UNITY_UNROLL
                for (int i = -GAUSSIAN_RADIUS; i <= GAUSSIAN_RADIUS; ++i)
                {
                    float2 uv_i = uv + stepUV * i;
                    half3 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv_i).rgb;
                    half coc  = ComputeDofMask(uv_i);
                    // 预乘 CoC：焦内颜色不进核；邻居比中心更清晰则降权
                    half w = GAUSSIAN_WEIGHTS[i + GAUSSIAN_RADIUS] * coc * saturate(1.0h - (coc0 - coc));
                    sum.rgb += col * w;
                    sum.a   += w;
                }

                if (sum.a < 1e-4)
                    return half4(centerColor, 1.0h);

                return half4(sum.rgb / sum.a, 1.0h);
            }
            ENDHLSL
        }

        // 景深(去光晕) 合成
        Pass
        {
            Name "DofCoCComposite"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDofCoCComposite
            #pragma shader_feature_local_fragment _ DEBUG_MASK_VIEW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            SAMPLER(sampler_BlitTexture);
            TEXTURE2D_X(_RadialBlurLowTex);
            SAMPLER(sampler_RadialBlurLowTex);

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float _FocusDistance;
                float _FocusRange;
                float _FocusFalloff;
                float _BlurNear;
                float _BlurFar;
            CBUFFER_END

            half ComputeDofMask(float2 uv)
            {
                float rawDepth    = SAMPLE_TEXTURE2D_X(_CameraDepthTexture, sampler_CameraDepthTexture, uv).r;
                float linearDepth = LinearEyeDepth(rawDepth, _ZBufferParams);

                float nearBound = _FocusDistance - _FocusRange;
                float farBound  = _FocusDistance + _FocusRange;
                float falloff   = max(_FocusFalloff, 1e-4);

                half nearCoc = _BlurNear > 0.5h
                    ? saturate((nearBound - linearDepth) / falloff)
                    : 0.0h;
                half farCoc = _BlurFar > 0.5h
                    ? saturate((linearDepth - farBound) / falloff)
                    : 0.0h;

                return max(nearCoc, farCoc);
            }

            half4 FragDofCoCComposite(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);

                half4 original = SAMPLE_TEXTURE2D_X(_BlitTexture,      sampler_BlitTexture,      uv);
                half4 blurred  = SAMPLE_TEXTURE2D_X(_RadialBlurLowTex, sampler_RadialBlurLowTex, uv);
                half coc = ComputeDofMask(uv);
                half mask = saturate(sqrt(coc * 6.28318530718h)) * _Intensity;

                #if defined(DEBUG_MASK_VIEW)
                    return half4(mask * 0.5 + original.rgb * 0.5, 1.0h);
                #endif

                half4 result = original;
                result.rgb = lerp(original.rgb, blurred.rgb, mask);
                return result;
            }
            ENDHLSL
        }

        // 景深(散景) Pass 5：有符号 CoC
        Pass
        {
            Name "DofBokehCoc"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDofBokehCoc

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _FocusDistance;
                float _FocusRange;
                float _BokehRadius;
            CBUFFER_END

            half FragDofBokehCoc(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                float rawDepth = SAMPLE_TEXTURE2D_X(_CameraDepthTexture, sampler_CameraDepthTexture, uv).r;
                float depth = LinearEyeDepth(rawDepth, _ZBufferParams);

                float coc = (depth - _FocusDistance) / max(_FocusRange, 1e-4);
                coc = clamp(coc, -1.0, 1.0) * _BokehRadius;
                return coc;
            }
            ENDHLSL
        }

        // 景深(散景) Pass 6：半分辨率预滤波，alpha 存 CoC
        Pass
        {
            Name "DofBokehPreFilter"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDofBokehPreFilter

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            SAMPLER(sampler_BlitTexture);
            TEXTURE2D_X(_CoCTex);
            SAMPLER(sampler_CoCTex);

            float4 _BlitTexture_TexelSize;

            half Weigh(half3 c)
            {
                return 1.0h / (1.0h + max(max(c.r, c.g), c.b));
            }

            half4 FragDofBokehPreFilter(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                float4 o = _BlitTexture_TexelSize.xyxy * float2(-0.5, 0.5).xxyy;

                half3 s0 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv + o.xy).rgb;
                half3 s1 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv + o.zy).rgb;
                half3 s2 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv + o.xw).rgb;
                half3 s3 = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv + o.zw).rgb;
                half w0 = Weigh(s0);
                half w1 = Weigh(s1);
                half w2 = Weigh(s2);
                half w3 = Weigh(s3);

                half3 color = s0 * w0 + s1 * w1 + s2 * w2 + s3 * w3;
                color /= max(w0 + w1 + w2 + w3, 0.00001h);

                half coc0 = SAMPLE_TEXTURE2D_X(_CoCTex, sampler_CoCTex, uv + o.xy).r;
                half coc1 = SAMPLE_TEXTURE2D_X(_CoCTex, sampler_CoCTex, uv + o.zy).r;
                half coc2 = SAMPLE_TEXTURE2D_X(_CoCTex, sampler_CoCTex, uv + o.xw).r;
                half coc3 = SAMPLE_TEXTURE2D_X(_CoCTex, sampler_CoCTex, uv + o.zw).r;
                half cocMin = min(min(min(coc0, coc1), coc2), coc3);
                half cocMax = max(max(max(coc0, coc1), coc2), coc3);
                half coc = cocMax >= -cocMin ? cocMax : cocMin;

                return half4(color, coc);
            }
            ENDHLSL
        }

        // 景深(散景) Pass 7：圆形孔径核，前景/背景分离
        Pass
        {
            Name "DofBokeh"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDofBokeh

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            SAMPLER(sampler_BlitTexture);

            float4 _BlitTexture_TexelSize;

            CBUFFER_START(UnityPerMaterial)
                float _BokehRadius;
            CBUFFER_END

            static const int kernelSampleCount = 22;
            static const float2 kernel[22] = {
                float2(0, 0),
                float2(0.53333336, 0),
                float2(0.3325279, 0.4169768),
                float2(-0.11867785, 0.5199616),
                float2(-0.48051673, 0.2314047),
                float2(-0.48051673, -0.23140468),
                float2(-0.11867763, -0.51996166),
                float2(0.33252785, -0.4169769),
                float2(1, 0),
                float2(0.90096885, 0.43388376),
                float2(0.6234898, 0.7818315),
                float2(0.22252098, 0.9749279),
                float2(-0.22252095, 0.9749279),
                float2(-0.62349, 0.7818314),
                float2(-0.90096885, 0.43388382),
                float2(-1, 0),
                float2(-0.90096885, -0.43388376),
                float2(-0.6234896, -0.7818316),
                float2(-0.22252055, -0.974928),
                float2(0.2225215, -0.9749278),
                float2(0.6234897, -0.7818316),
                float2(0.90096885, -0.43388376),
            };

            half Weigh(half coc, half radius)
            {
                return saturate((coc - radius + 2.0h) / 2.0h);
            }

            half4 FragDofBokeh(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                half coc = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv).a;

                half3 bgColor = 0;
                half3 fgColor = 0;
                half bgWeight = 0;
                half fgWeight = 0;

                UNITY_LOOP
                for (int k = 0; k < kernelSampleCount; k++)
                {
                    float2 o = kernel[k] * _BokehRadius;
                    half radius = length(o);
                    o *= _BlitTexture_TexelSize.xy;
                    half4 s = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv + o);

                    half bgW = Weigh(max(0.0h, min(s.a, coc)), radius);
                    bgColor += s.rgb * bgW;
                    bgWeight += bgW;

                    half fgW = Weigh(-s.a, radius);
                    fgColor += s.rgb * fgW;
                    fgWeight += fgW;
                }

                bgColor *= 1.0h / (bgWeight + (bgWeight == 0.0h ? 1.0h : 0.0h));
                fgColor *= 1.0h / (fgWeight + (fgWeight == 0.0h ? 1.0h : 0.0h));
                half bgfg = min(1.0h, fgWeight * 3.14159265359h / kernelSampleCount);
                half3 color = lerp(bgColor, fgColor, bgfg);
                return half4(color, bgfg);
            }
            ENDHLSL
        }

        // 景深(散景) Pass 8：4-tap 后处理
        Pass
        {
            Name "DofBokehPostFilter"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDofBokehPostFilter

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            SAMPLER(sampler_BlitTexture);
            float4 _BlitTexture_TexelSize;

            half4 FragDofBokehPostFilter(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                float4 o = _BlitTexture_TexelSize.xyxy * float2(-0.5, 0.5).xxyy;
                half4 s =
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv + o.xy) +
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv + o.zy) +
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv + o.xw) +
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv + o.zw);
                return s * 0.25h;
            }
            ENDHLSL
        }

        // 景深(散景) Pass 9：与原图合成
        Pass
        {
            Name "DofBokehCombine"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDofBokehCombine
            #pragma shader_feature_local_fragment _ DEBUG_MASK_VIEW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            SAMPLER(sampler_BlitTexture);
            TEXTURE2D_X(_CoCTex);
            SAMPLER(sampler_CoCTex);
            TEXTURE2D_X(_DoFTex);
            SAMPLER(sampler_DoFTex);

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
            CBUFFER_END

            half4 FragDofBokehCombine(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                half4 source = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BlitTexture, uv);
                half coc = SAMPLE_TEXTURE2D_X(_CoCTex, sampler_CoCTex, uv).r;
                half4 dof = SAMPLE_TEXTURE2D_X(_DoFTex, sampler_DoFTex, uv);

                half dofStrength = smoothstep(0.1h, 1.0h, abs(coc));
                half mask = (1.0h - (1.0h - dofStrength) * (1.0h - dof.a)) * _Intensity;

                #if defined(DEBUG_MASK_VIEW)
                    return half4(mask * 0.5h + source.rgb * 0.5h, 1.0h);
                #endif

                source.rgb = lerp(source.rgb, dof.rgb, mask);
                return source;
            }
            ENDHLSL
        }
    }
}
