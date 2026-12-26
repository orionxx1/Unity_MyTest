Shader "sdf/Face_RampColorCustom"
{
    Properties
    {
	    _Smoothness("Smoothness", Range(0,1)) = 0.1

        _ShadowFadeCol("ShadowFadeCol", Color) = (0,0,0,1)
        _ShadowCol("ShadowCol", Color) = (0,0,0,1)
        _ShallowFadeCol("ShallowFadeCol", Color) = (0,0,0,1)
        _ShallowCol("ShallowCol", Color) = (0,0,0,1)
        _SSSCol("SSSCol", Color) = (0,0,0,1)
        _FrontCol("FrontCol", Color) = (0,0,0,1)
        _ForwardCol("ForwardCol", Color) = (0,0,0,1)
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

            float _Smoothness;

            float4 _ShadowFadeCol;
            float4 _ShadowCol;
            float4 _ShallowFadeCol;
            float4 _ShallowCol;
            float4 _SSSCol;
            float4 _FrontCol;
            float4 _ForwardCol;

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

            fixed4 frag (v2f i) : SV_Target
            {
                float4 color = float4(0, 0, 0, 1);

                _Smoothness *= 1.5;
                float OneMinusSmoothness = 1 - _Smoothness;

                float DiffuseBias = i.uv.r * 2 - 1;
                DiffuseBias *= 1.5;

                float ShadowFade_T = (DiffuseBias + 1.5) / OneMinusSmoothness + 0;
                float ShadowFade = saturate(1 -ShadowFade_T);

                float Shadow_T = (DiffuseBias + 0.5) / _Smoothness + 0.5;
                float Shadow = saturate(min(1 - Shadow_T, ShadowFade_T));

                float ShallowFade_T = (DiffuseBias + 0.0) / OneMinusSmoothness + 0.5;
                float ShallowFade = saturate(min(1 - ShallowFade_T, Shadow_T));

                float Shallow_T = (DiffuseBias - 0.5) / _Smoothness + 0.5;
                float Shallow = saturate(min(1 - Shallow_T, ShallowFade_T));

                float SSS_T = (DiffuseBias - 0.5) / _Smoothness - 0.5;
                float SSS = saturate(min(1 - SSS_T, Shallow_T));

                float Front_T = 1 - ((DiffuseBias - 0.5) / OneMinusSmoothness + 1.5);
                float Front = saturate(min(1 - Front_T, SSS_T));

                float Forward = (DiffuseBias - 2.0) / OneMinusSmoothness + 1.5;
                Forward = saturate(Forward);

                color.rgb = ShadowFade  * _ShadowFadeCol.rgb    + 
                            Shadow      * _ShadowCol.rgb        + 
                            ShallowFade * _ShallowFadeCol.rgb   + 
                            Shallow     * _ShallowCol.rgb       + 
                            SSS         * _SSSCol.rgb           + 
                            Front       * _FrontCol.rgb         + 
                            Forward     * _ForwardCol.rgb;

                return color;
            }
            ENDCG
        }
    }
}