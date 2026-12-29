#pragma target 3.5
#pragma multi_compile_local _ KUWAHARA_URP

#ifdef KUWAHARA_URP
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

    float4 _KuwaharaTexelSize;
    float _Intensity;

    float4 SampleSource(float2 uv)
    {
        return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
    }
#else
    // Keep the original Graphics.Blit entry point for the downloaded components.
    #include "UnityCG.cginc"
    struct Varyings
    {
        float2 texcoord : TEXCOORD0;
        float4 vertex : SV_POSITION;
    };

    Varyings Vert(appdata_img v)
    {
        Varyings o;
        o.vertex = UnityObjectToClipPos(v.vertex);
        o.texcoord = v.texcoord;
        return o;
    }

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    #define _KuwaharaTexelSize _MainTex_TexelSize

    float4 SampleSource(float2 uv)
    {
        return tex2Dlod(_MainTex, float4(uv, 0, 0));
    }
#endif

float4 BlendKuwahara(float2 uv, float4 filtered)
{
#ifdef KUWAHARA_URP
    float4 source = SampleSource(uv);
    return float4(lerp(source.rgb, filtered.rgb, _Intensity), source.a);
#else
    return filtered;
#endif
}
