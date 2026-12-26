Shader "GlassCrystal/Diamond Texture Approx"
{
    Properties
    {
        [NoScaleOffset] _FacetMap ("Facet data (linear RGBA)", 2D) = "gray" {}
        _Parallax ("Internal parallax", Range(0,0.18)) = 0.075
        _InternalLight ("Main light on internal facets", Range(0,6)) = 2.9
        _Dispersion ("Edge dispersion", Range(0,1)) = 0.44
        _Brilliance ("Studio fill", Range(0,2)) = 0.65
        _Distortion ("Background refraction", Range(0,0.12)) = 0.045
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "DiamondTextureForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite Off
            Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            TEXTURE2D(_FacetMap);
            SAMPLER(sampler_FacetMap);
            CBUFFER_START(UnityPerMaterial)
                float _Parallax, _InternalLight, _Dispersion, _Brilliance, _Distortion;
            CBUFFER_END
            struct Attributes { float3 pos : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };
            Varyings Vert(Attributes a)
            {
                Varyings o;
                o.world = TransformObjectToWorld(a.pos);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(a.normal);
                o.uv = a.uv;
                return o;
            }
            // RG 存局部虚拟法线的 X、Z 分量。把法线翻到可见半球，模拟两面可见的内部切面。
            half3 FacetNormal(half4 data, half3 view)
            {
                half2 xz = data.rg * 2 - 1;
                half3 n = TransformObjectToWorldNormal(float3(xz.x,sqrt(saturate(1-dot(xz,xz))),xz.y));
                return dot(n,view)<0 ? -n : n;
            }
            half3 InternalLayer(half4 data, half3 view, half3 halfway, Light sun)
            {
                half3 n = FacetNormal(data,view);
                half highlight = saturate(dot(n,halfway));
                half window = smoothstep(0.68,0.95,highlight);
                half studio = smoothstep(0.38,0.53,abs(mul((float3x3)UNITY_MATRIX_V,reflect(-view,n)).x));
                half3 color = (0.018 + studio*data.a*0.55)*_Brilliance
                    + sun.color*(_InternalLight*window*window*(0.3+0.7*data.a));
                // B 是到最近三角边的距离，A 是面内常量。色散只出现在受光的棱边。
                half edge = 1-smoothstep(0,0.52,data.b);
                half3 spectrum = saturate(1.5-abs(frac(data.a+dot(n,view)*0.18+half3(0,.333,.667))*6-3));
                return color + spectrum*edge*_Dispersion*(0.2+window)*sun.color;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 v = GetWorldSpaceNormalizeViewDir(i.world);
                float3 n = normalize(i.normal);
                float3 ray = refract(-v,n,1.0/2.417);
                float2 shift = TransformWorldToObjectDir(ray).xz*_Parallax;
                half4 nearFacet = SAMPLE_TEXTURE2D(_FacetMap,sampler_FacetMap,i.uv+shift);
                half4 farFacet = SAMPLE_TEXTURE2D(_FacetMap,sampler_FacetMap,i.uv*1.37-shift*1.8+float2(.19,.31));
                Light sun = GetMainLight();
                half3 halfway = SafeNormalize(v+sun.direction);
                half3 body = lerp(InternalLayer(farFacet,v,halfway,sun),InternalLayer(nearFacet,v,halfway,sun),0.28+nearFacet.a*0.43);
                float2 uv = GetNormalizedScreenSpaceUV(i.clip);
                float2 delta = mul((float3x3)UNITY_MATRIX_V,ray+v).xy*_Distortion;
                delta.x *= _ScreenParams.y/_ScreenParams.x;
                body += SampleSceneColor(saturate(uv+delta))*0.13;
                float3 r = reflect(-v,n);
                half3 surface = GlossyEnvironmentReflection(r,0.025,1)
                    + 3*sun.color*pow(saturate(dot(n,halfway)),128);
                half fresnel = 0.172+0.828*pow(1-saturate(dot(n,v)),5);
                return half4(lerp(body,surface,fresnel),1);
            }
            ENDHLSL
        }
    }
}
