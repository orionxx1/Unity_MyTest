Shader "sdf/SDFBlend"
{
    Properties
    {
        _MainTex1 ("Texture", 2D) = "white" {}
        _MainTex2 ("Texture", 2D) = "white" {}
        _MainTex3 ("Texture", 2D) = "white" {}
        _MainTex4 ("Texture", 2D) = "white" {}
        _MainTex5 ("Texture", 2D) = "white" {}
        _MainTex6 ("Texture", 2D) = "white" {}
        _MainTex7 ("Texture", 2D) = "white" {}
        _MainTex8 ("Texture", 2D) = "white" {}

        [Toggle] _LightingMode("受光模式", int) = 0
	    _delta ("过度范围", Range(0, 0.1)) = 0.01
        _delta1 ("阈值", Range(-0.5, 0.5)) = 0
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            CGPROGRAM

            #pragma vertex vert
            #pragma fragment frag

            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            sampler2D _MainTex1;
            sampler2D _MainTex2;
            sampler2D _MainTex3;
            sampler2D _MainTex4;
            sampler2D _MainTex5;
            sampler2D _MainTex6;
            sampler2D _MainTex7;
            sampler2D _MainTex8;

            int _LightingMode;
			float _delta;
            float _delta1;

            fixed4 frag (v2f i) : SV_Target
            {
				fixed4 col0 = 0;
				fixed4 col1 = tex2D(_MainTex1, i.uv);
                fixed4 col2 = tex2D(_MainTex2, i.uv); 
                fixed4 col3 = tex2D(_MainTex3, i.uv); 
                fixed4 col4 = tex2D(_MainTex4, i.uv); 
                fixed4 col5 = tex2D(_MainTex5, i.uv); 
                fixed4 col6 = tex2D(_MainTex6, i.uv); 
                fixed4 col7 = tex2D(_MainTex7, i.uv); 
                fixed4 col8 = tex2D(_MainTex8, i.uv);

                float4 color = float4(0, 0, 0, 1);

                float cols[9];

                cols[0] = 0;
                cols[1] = col1.r;
                cols[2] = col2.r;
                cols[3] = col3.r;
                cols[4] = col4.r;
                cols[5] = col5.r;
                cols[6] = col6.r;
                cols[7] = col7.r;
                cols[8] = col8.r;

                float totalBrightRatio = 0.0;           // 最终结果：亮部占总时间的比例 (0.0 - 1.0)
                const float segmentStep = 1.0 / 8.0;    // 每一段占总进度的 1/8 (即 0.125)
                const float threshold = 0.5;            // 亮度阈值
                for (int k = 0; k < 8; k++)
                {
                    float valStart = cols[k];
                    float valEnd = cols[k+1];

                    bool startIsBright = valStart >= threshold;
                    bool endIsBright   = valEnd >= threshold;

                    if (startIsBright && endIsBright)
                    {
                        totalBrightRatio += segmentStep;
                    }
                    else if (!startIsBright && !endIsBright)
                    {
                        //totalBrightRatio += 0.0;
                    }
                    else
                    {
                        float t = (threshold - valStart) / (valEnd - valStart);

                        float brightFraction = startIsBright ? t : (1.0 - t);
        
                        totalBrightRatio += brightFraction * segmentStep;
                    }
                }
                color = totalBrightRatio;

                if (_LightingMode > 0)
                {
                    color = smoothstep(0.5- _delta, 0.5+ _delta, totalBrightRatio + min(_delta1,0.5-_delta));
                }

                return color;
            }
            ENDCG
        }
    }
}