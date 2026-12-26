Shader "PuzzleSystem/PolyPuzzleSDF"
{
    Properties
    {
        _MainTex         ("Source Image",     2D)    = "white" {}
        _BorderThickness ("Border Thickness", Float) = 4.0
        _InnerPadding    ("Inner Padding",    Float) = 6.0
        _CornerRadius    ("Corner Radius",    Float) = 10.0
        _BorderColor     ("Border Color",     Color) = (0, 0, 0, 1)
        _InnerColor      ("Inner Color",      Color) = (1, 1, 1, 1)
        _CellWidth       ("Cell Width (px)",  Float) = 100.0
        _CellHeight      ("Cell Height (px)", Float) = 100.0

        // UGUI stencil
        _StencilComp     ("Stencil Comparison", Float) = 8
        _Stencil         ("Stencil ID",         Float) = 0
        _StencilOp       ("Stencil Operation",  Float) = 0
        _StencilWriteMask("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask",  Float) = 255
        _ColorMask       ("Color Mask",         Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue"             = "Transparent"
            "IgnoreProjector"   = "True"
            "RenderType"        = "Transparent"
            "PreviewType"       = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref       [_Stencil]
            Comp      [_StencilComp]
            Pass      [_StencilOp]
            ReadMask  [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv0    : TEXCOORD0; 
                float2 uv1    : TEXCOORD1;  // cell-local pos (0-1)
                float2 uv2    : TEXCOORD2;  // x = packed border flags
                float4 color  : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                float2 imageUV  : TEXCOORD0;
                float2 cellUV   : TEXCOORD1; 
                float  flags    : TEXCOORD2;
                float4 color    : COLOR;
                float4 wpos     : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4    _ClipRect;
            float     _BorderThickness;
            float     _InnerPadding;
            float     _CornerRadius;
            fixed4    _BorderColor;
            fixed4    _InnerColor;
            float     _CellWidth;
            float     _CellHeight;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex  = UnityObjectToClipPos(v.vertex);
                o.imageUV = v.uv0;
                o.cellUV  = v.uv1;
                o.flags   = v.uv2.x;
                o.color   = v.color;
                o.wpos    = v.vertex;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float f = floor(i.flags + 0.5);
                float hasL = step(0.5, fmod(f, 2.0));               // bit 0
                float hasB = step(0.5, fmod(floor(f / 2.0), 2.0));  // bit 1
                float hasR = step(0.5, fmod(floor(f / 4.0), 2.0));  // bit 2
                float hasT = step(0.5, fmod(floor(f / 8.0), 2.0));  // bit 3

                float2 cellPx = i.cellUV * float2(_CellWidth, _CellHeight);
                float halfW = _CellWidth  * 0.5;
                float halfH = _CellHeight * 0.5;


                float maxDist = min(_CellWidth, _CellHeight); 
                float dL = cellPx.x + halfW;
                float dR = halfW - cellPx.x;
                float dB = cellPx.y + halfH;
                float dT = halfH - cellPx.y;

                dL = lerp(maxDist, dL, hasL);
                dR = lerp(maxDist, dR, hasR);
                dB = lerp(maxDist, dB, hasB);
                dT = lerp(maxDist, dT, hasT);

                float boxDist = min(min(dL, dR), min(dB, dT));

                float r = _CornerRadius;
                float cd = maxDist;

                // Top-left
                float tlR = hasT * hasL * r;
                if (tlR > 0.0 && cellPx.x < -halfW + tlR && cellPx.y > halfH - tlR)
                    cd = min(cd, tlR - length(cellPx - float2(-halfW + tlR, halfH - tlR)));

                // Top-right
                float trR = hasT * hasR * r;
                if (trR > 0.0 && cellPx.x > halfW - trR && cellPx.y > halfH - trR)
                    cd = min(cd, trR - length(cellPx - float2(halfW - trR, halfH - trR)));

                // Bottom-left
                float blR = hasB * hasL * r;
                if (blR > 0.0 && cellPx.x < -halfW + blR && cellPx.y < -halfH + blR)
                    cd = min(cd, blR - length(cellPx - float2(-halfW + blR, -halfH + blR)));
                
                // Bottom-right
                float brR = hasB * hasR * r;
                if (brR > 0.0 && cellPx.x > halfW - brR && cellPx.y < -halfH + brR)
                    cd = min(cd, brR - length(cellPx - float2(halfW - brR, -halfH + brR)));

                float finalDist = min(boxDist, cd);

                float alpha = smoothstep(-1.0, 0.5, finalDist);

                float outerBorder = 1.0 - smoothstep(_BorderThickness - 0.5, _BorderThickness + 0.5, finalDist);
                outerBorder *= step(0.0, finalDist);

                float innerPad    = 1.0 - smoothstep(_BorderThickness + _InnerPadding - 0.5,
                                                     _BorderThickness + _InnerPadding + 0.5, finalDist);
                innerPad *= (1.0 - outerBorder); 
                innerPad *= step(0.0, finalDist);

                fixed4 texCol  = tex2D(_MainTex, i.imageUV) * i.color;
                fixed4 outCol  = texCol;
                outCol = lerp(outCol, _InnerColor,  innerPad);
                outCol = lerp(outCol, _BorderColor, outerBorder);
                outCol.a *= alpha;

                #ifdef UNITY_UI_CLIP_RECT
                    outCol.a *= UnityGet2DClipping(i.wpos.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(outCol.a - 0.001);
                #endif

                return outCol;
            }
            ENDCG
        }
    }
}
