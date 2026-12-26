Shader "Hidden/Custom/BurshFilter"
{
    Properties
    {
        [Header(Brush)]
        _BrushMask ("Brush Mask", 2D) = "white" {}
        _FadeAmount ("Fade Amount", Range(0, 1)) = 0
        _step("step count", int) = 2
        _BrushAngleRange ("Brush Angle Range (deg)", Range(0, 180)) = 180
        _BrushContentSize ("Brush Content Size", Vector) = (0.92, 0.42, 0, 0)
        _CellTexScale ("Cell Color Scale", Float) = 0.3
        _CellColorAlpha ("Cell Color Alpha", Range(0, 1)) = 0.75

        [Header(Cell Source)]
        [KeywordEnum(Grid, Packed)] _CELL_SOURCE ("Cell Source", Float) = 0
        _CellUVMap ("Packed Cell UV", 2D) = "black" {}

        [Header(Debug)]
        [KeywordEnum(Off, UVColor, Checker, Center)] _BRUSH_DEBUG ("Debug Mode", Float) = 0
        _DebugLayer ("Debug Layer", Range(0, 6)) = 0
        _CheckerCells ("Checker Divisions", Range(2, 16)) = 8
        _OutOfRangeColor ("Hole / Out Of Range", Color) = (0, 0.35, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        LOD 100
        ZTest Always
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BurshFilterFade"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragFade
            // Grid：运行时方格 + BrushSample；Packed：采烘培 CellUV
            #pragma multi_compile_local _CELL_SOURCE_GRID _CELL_SOURCE_PACKED
            // Off 走笔刷；其余只画格子调试，不混原图
            #pragma multi_compile_local _BRUSH_DEBUG_OFF _BRUSH_DEBUG_UVCOLOR _BRUSH_DEBUG_CHECKER _BRUSH_DEBUG_CENTER

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_BrushMask);
            SAMPLER(sampler_BrushMask);
            TEXTURE2D(_CellUVMap);

            CBUFFER_START(UnityPerMaterial)
                float _FadeAmount;
                half _BrushAngleRange;
                half2 _BrushContentSize;
                half _CellTexScale;
                half _PackedTiling;
                half _DebugLayer;
                half _CheckerCells;
                int _step;
                half _CellColorAlpha;
                half4 _OutOfRangeColor;
                half4 _CellUVMap_ST;
            CBUFFER_END

            // 多层错开格网：Fade 前进按层盖上，回退按层揭开；Packed 用不同 scale/offset 叠同一张图补洞。
            #define LAYER_COUNT 7
            // 一枚章写满在「本层 0–1」里拉多长；>1 才能用 seed 错开。下一层相对本层提前 1/duration。
            #define BRUSH_APPEAR_DURATION 3.0

            static const float2 kLayerScale[LAYER_COUNT] =
            {
                half2(4.0, 4.0),
                half2(3.0, 3.0),
                half2(5.0, 5.0),
                half2(3.0, 3.0),
                half2(6.0, 6.0),
                half2(4.0, 4.0),
                half2(3.0, 3.0)
            };

            static const float2 kLayerOffset[LAYER_COUNT] =
            {
                half2(0.00, 0.00),
                half2(2.37, 3.61),
                half2(0.68, 1.06),
                half2(1.12, 0.24),
                half2(0.19, 1.43),
                half2(0.91, 0.77),
                half2(1.55, 0.33)
            };

            static const uint kLayerSeed[LAYER_COUNT] =
            {
                1u, 17u, 41u, 73u, 101u, 139u, 177u
            };

            uint HashUInt(uint x)
            {
                x ^= x >> 16;
                x *= 0x7feb352du;
                x ^= x >> 15;
                x *= 0x846ca68bu;
                x ^= x >> 16;
                return x;
            }

            float Hash01(int2 cell, uint ch)
            {
                uint h = HashUInt((uint)cell.x * 1597334677u ^ (uint)cell.y * 3812015801u ^ ch);
                return h * (1.0 / 4294967295.0);
            }

            float2 Rotate2D(float2 p, float angle)
            {
                float s = sin(angle);
                float c = cos(angle);
                return float2(p.x * c - p.y * s, p.x * s + p.y * c);
            }

            // 屏幕 UV → 烘培图 UV。scale/8 让第 0 层（scale=8）大约铺满一张图；offset 错开补洞。
            float2 PackedLookupUV(float2 uv, float2 scale, float2 offset)
            {
                return uv * _CellUVMap_ST.xy * scale + offset;
            }

            // 与 PackedLookupUV 同一套缩放，把 pack 空间的位移变回屏幕。
            float2 PackedMapScale(float2 scale)
            {
                return max(_CellUVMap_ST.xy * scale, 1e-4);
            }

            // Grid：规则方格里放一枚旋转笔触。图章必须整颗塞进格子，所以会缩小、留缝。
            float4 BrushSample(float2 uv, float2 scale, float2 offset, uint layerSeed, float factor)
            {
                float2 baseUV = PackedLookupUV(uv, scale, offset);
                int2 cell = (int2)floor(baseUV);
                float2 fracUV = frac(baseUV);

                float hAngle = Hash01(cell, layerSeed + 1u);
                float hScale = Hash01(cell, layerSeed + 2u);
                float hOx    = Hash01(cell, layerSeed + 3u);
                float hOy    = Hash01(cell, layerSeed + 4u);

                float angle = (hAngle * 2.0 - 1.0) * radians(_BrushAngleRange);

                // 旋转后笔触的轴对齐包围盒；sMax 保证 AABB 落在 0.9 格内。
                float2 content = max(_BrushContentSize, float2(0.05, 0.05));
                float2 halfContent = content * 0.5;
                float ac = abs(cos(angle));
                float as = abs(sin(angle));
                float2 aabb = float2(
                    halfContent.x * ac + halfContent.y * as,
                    halfContent.x * as + halfContent.y * ac) * 2.0;

                float sMax = 0.9 / max(max(aabb.x, aabb.y), 1e-4);
                float sMin = sMax * 0.55;
                float stampScale = lerp(sMin, sMax, hScale);

                // 缩小后剩下的边距里随机挪图章，仍不越出格子。
                float2 margin = max(1.0 - stampScale * aabb, 0.0);
                float2 stampOffset = (float2(hOx, hOy) * 2.0 - 1.0) * (0.5 * margin);

                float2 stampCenterLocal = float2(0.5, 0.5) + stampOffset;
                float2 cellCenterSS = ((float2)cell + 0.5 - offset) / scale;
                float2 stampCenterSS = cellCenterSS + stampOffset / scale;

                // 格内点 → 笔触局部 UV，出 [0,1] 则本像素不属于这枚章。
                float2 maskLocal = fracUV - stampCenterLocal;
                maskLocal = Rotate2D(maskLocal, -angle) / stampScale;
                float2 brushUV = maskLocal / content + 0.5;

                half mask = 0.0h;
                if (all(brushUV >= 0.0) && all(brushUV <= 1.0))
                    mask = SAMPLE_TEXTURE2D(_BrushMask, sampler_BrushMask, brushUV).r;
                mask *= step(0.01h, mask);

                // Fade：mask 高的区域先出现（step 阈值从 1 降到 0）。
                factor = saturate(factor);
                float blend = step(1.0 - factor, mask) * sqrt(factor);
                mask *= blend;

                // 绕图章中心、沿笔触轴缩放后采当前帧，整块颜色像一团颜料。
                float2 colorLocal = uv - stampCenterSS;
                colorLocal = Rotate2D(colorLocal, -angle);
                float2 colorUV = colorLocal * _CellTexScale * stampScale + stampCenterSS;
                half3 brushColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, colorUV).rgb;

                return float4(brushColor, mask);
            }
 
            // Packed：格子形状已烘在图上。RG=章内 UV 采 Mask；BA=中心。取色角由中心哈希，与外形角无关。
            float4 BrushSamplePacked(float2 uv, float2 scale, float2 offset, uint layerSeed, float layerTime)
            {
                float2 packUV = PackedLookupUV(uv, scale, offset);
                float4 packed = SAMPLE_TEXTURE2D(_CellUVMap, sampler_PointRepeat, packUV);

                float2 brushUV = packed.rg;   // 章内 0–1，烘培时已含旋转
                float2 centerLocal = packed.ba * 3.0 - 1.0;
                int2 centerId = (int2)(frac(centerLocal) * 255.0 + 0.5);

                float brushSeed = Hash01(centerId, layerSeed + 23u);
                half mask = SAMPLE_TEXTURE2D(_BrushMask, sampler_LinearClamp, brushUV).r;

                // layerTime：本层窗口 0→1。wipe 从 duration 降到 0；seed 越大越早写满。
                float appearDuration = BRUSH_APPEAR_DURATION;
                float wipe = lerp(appearDuration, 0.0, saturate(layerTime));
                float seedShift = (appearDuration - 1.0) * brushSeed;
                float revealGap = saturate(wipe - seedShift);
                mask = saturate(mask - revealGap);

                float2 centerPack = floor(packUV) + centerLocal;
                float2 dPack = packUV - centerPack;
                float2 stampCenterSS = uv - dPack / PackedMapScale(scale);

                float hAngle = Hash01(centerId, layerSeed + 11u);
                float angle = (hAngle * 2.0 - 1.0) * radians(_BrushAngleRange);

                float2 colorLocal = uv - stampCenterSS;
                colorLocal = Rotate2D(colorLocal, -angle);
                float2 colorUV = colorLocal * _CellTexScale + stampCenterSS;
                half3 brushColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearRepeat, colorUV).rgb;

                //brushColor = 0;
                //brushColor.r = mask * 0.5;
                //brushColor.b = cellMask * 0.5;
                //brushColor.rg = brushUV * 0.5;


                return float4(brushColor, mask);
            }

            // Packed Debug：空洞用 _OutOfRangeColor；Center 显示 packed.ba。
            half3 DebugPackedColor(float2 uv)
            {
                int layer = (int)clamp(round(_DebugLayer), 0, LAYER_COUNT - 1);
                float2 packUV = PackedLookupUV(uv, kLayerScale[layer], kLayerOffset[layer]);
                float4 packed = SAMPLE_TEXTURE2D(_CellUVMap, sampler_PointRepeat, packUV);
                float2 cellUV = packed.rg;
                bool occupied = dot(packed, packed) > 1e-6;

            #if defined(_BRUSH_DEBUG_CHECKER)
                float div = max(_CheckerCells, 2.0);
                float2 f = floor(saturate(cellUV) * div);
                float c = frac((f.x + f.y) * 0.5) > 0.25 ? 0.9 : 0.15;
                return occupied ? c.xxx : _OutOfRangeColor.rgb;
            #elif defined(_BRUSH_DEBUG_CENTER)
                return occupied ? half3(packed.ba, 0.0) : _OutOfRangeColor.rgb;
            #else
                return occupied ? half3(cellUV, 0.0) : _OutOfRangeColor.rgb;
            #endif
            }

            // Grid Debug：规则格内 UV / 棋盘；Center 显示格中心（0.5, 0.5）。
            half3 DebugCellColor(float2 uv)
            {
                int layer = (int)clamp(round(_DebugLayer), 0, LAYER_COUNT - 1);
                float2 scale = kLayerScale[layer];
                float2 offset = kLayerOffset[layer];
                float2 baseUV = PackedLookupUV(uv, scale, offset);
                float2 cellUV = frac(baseUV);

            #if defined(_BRUSH_DEBUG_CHECKER)
                float div = max(_CheckerCells, 2.0);
                float2 f = floor(cellUV * div);
                float c = frac((f.x + f.y) * 0.5) > 0.25 ? 0.9 : 0.15;
                return c.xxx;
            #elif defined(_BRUSH_DEBUG_CENTER)
                return half3(0.5, 0.5, 0.0);
            #else
                return half3(cellUV, 0.0);
            #endif
            }

            half4 FragFade(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = UnityStereoTransformScreenSpaceTex(input.texcoord);
                half4 source = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

            #if !defined(_BRUSH_DEBUG_OFF)
                #if defined(_CELL_SOURCE_PACKED)
                    source.rgb = DebugPackedColor(uv);
                #else
                    source.rgb = DebugCellColor(uv);
                #endif
                return source;
            #endif

                half fade = saturate(_FadeAmount);
                half3 color = source.rgb;
                //color = 0;
                half alpha = 0.0;
                const int step = min(_step, LAYER_COUNT);   // 实际叠层数；可改回 LAYER_COUNT

                UNITY_UNROLL
                for (int i = 0; i < step; i++)
                {
                    #if defined(_CELL_SOURCE_PACKED)
                        // 层窗口铺满 fade 的 0–1：第一层从 0 起，最后一层在 1 结束；相邻层重叠 1/duration。
                        float overlapInLayer = 1.0 / BRUSH_APPEAR_DURATION;
                        float layerCount = (float)step;
                        float layerSpan = 1.0 / max(layerCount - overlapInLayer * (layerCount - 1.0), 1e-4);
                        float layerStart = i * layerSpan * (1.0 - overlapInLayer);
                        float layerTime = saturate((fade - layerStart) / layerSpan);
                        float4 stroke = BrushSamplePacked(uv, kLayerScale[i], kLayerOffset[i], kLayerSeed[i], layerTime);
                    #else
                        float layerFactor = saturate(fade * step - i);
                        float4 stroke = BrushSample(uv, kLayerScale[i], kLayerOffset[i], kLayerSeed[i], layerFactor);
                    #endif
                    color = lerp(color, stroke.rgb, stroke.a * _CellColorAlpha); // a=笔触覆盖
                    //color =  stroke.rgb * stroke.a * _CellColorAlpha;
                    //color =  stroke.rgb;
                    alpha = max(alpha, stroke.a);
                }

                source.rgb = color.rgb;
                return source;
            }
            ENDHLSL
        }
    }
}
