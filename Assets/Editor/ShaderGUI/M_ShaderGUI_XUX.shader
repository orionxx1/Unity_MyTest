Shader "Custom/ShaderGUI_XUX_Preview"
{
    Properties
    {
        [Space(20)]
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor]   _BaseColor("Color", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Emission", Color) = (0, 0, 0, 0) // [HDR] 标记 HDR 颜色

        [Space(20)]
        [Title(Layout Demo)] // 上方粗体标题：[Title(标题)] 或 [Title(组名, 标题, 高度)]
        // [Main(组名, Keyword, on/off默认展开, on/off显示Toggle)] Float>0 为开；Keyword 空或 __ 则用 属性名_ON，_ 表示不写 Keyword
        [Main(DemoGroup, _DEMOGROUP_ON, on)] _DemoGroup("Demo Group", Float) = 1
        [Sub(DemoGroup)] _DemoFloat("Demo Float", Range(0, 1)) = 0.5 // [Sub(组名)] 进组，组折叠时隐藏
        [SubTitle(DemoGroup, ShowIf and ReadOnly)] // 组内小标题，随组折叠
        [ShowIf(_DemoGroup, Equal, 1)] // 条件显示：比较符 L/E/LE/G/NE/GE；多条默认 And，可写 [ShowIf(Or, _Prop, Equal, 1)]
        [Sub(DemoGroup)] _DemoShowIf("Visible when group On", Range(0, 1)) = 0.2
        [ReadOnly] // 只读灰显
        [Sub(DemoGroup)] _DemoReadOnly("Read Only", Range(0, 1)) = 0.8
        [Helpbox(This is a Helpbox)] // 属性上方 Helpbox；另有 [Tooltip(文本)]。参数勿用中文
        [Sub(DemoGroup)] _DemoHelp("With Helpbox", Float) = 0
        [Advanced] // 收入 Advanced 折叠块；[Advanced(标题)] 可换标题开新块
        [Sub(DemoGroup)] _DemoAdv0("Advanced 0", Float) = 0
        [Advanced]
        [Sub(DemoGroup)] _DemoAdv1("Advanced 1", Float) = 0
        [Hidden] // 默认隐藏，面板勾选「显示 Hidden 属性」后出现（不同于 HideInInspector）
        [Sub(DemoGroup)] _DemoHidden("Hidden Property", Float) = 0

        [Space(20)]
        [Main(KeywordGroup, _KEYA, off)] _KeywordGroup("Keyword Group", Float) = 0 // 勾选时 EnableKeyword(_KEYA)
        [Sub(KeywordGroup)] _AlwaysInGroup("Always in group", Float) = 0 // 组展开即显示
        [Sub(KeywordGroup_KEYA)] _OnlyWhenKeyword("Only when Keyword On", Float) = 0 // [Sub(组名_KEYWORD)] Keyword 开才显示

        [Space(20)]
        [Main(SurfaceOptions, _SURFACEOPTIONS, on)] _SurfaceOptions("Surface Options", Float) = 1
        [Sub(SurfaceOptions)]
        // 须与 ShaderGUISurfaceSetup.BlendPreset 一致。改此项会套用 Src/Dst/ZWrite/Queue；Custom 不改写，可手调
        [Enum(Opaque, 0, Cutout, 1, Alpha, 2, Premultiply, 3, Additive, 4, Multiply, 5, Custom, 6)] _BlendPreset("Blend Preset", Float) = 0
        [Sub(SurfaceOptions)] [ToggleUI] _AlphaClip("Alpha Clip", Float) = 0 // [ToggleUI] 画成开关；会写 _ALPHATEST_ON
        [ShowIf(_AlphaClip, Equal, 1)]
        [ShowIf(Or, _BlendPreset, Equal, 1)] // Clip 开 或 预设为 Cutout(1) 时显示 Cutoff
        [Sub(SurfaceOptions)] _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [ShowIf(_BlendPreset, GreaterEqual, 2)] // Alpha/Premultiply/Additive/Multiply/Custom 时显示
        [Sub(SurfaceOptions)] [ToggleUI] _PreserveSpecular("Preserve Specular", Float) = 1
        [Sub(SurfaceOptions)] [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2 // 也可 [Enum(Off,0, Front,1, Back,2)]
        [Sub(SurfaceOptions)] [ToggleUI] _ZWrite("ZWrite", Float) = 1
        [Sub(SurfaceOptions)] [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("ZTest", Float) = 4
        [Sub(SurfaceOptions)] [Enum(RGBA, 15, RGB, 14, None, 0)] _ColorMask("Color Mask", Float) = 15 // 名,值 成对
        [Sub(SurfaceOptions)] [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Src Blend", Float) = 1
        [Sub(SurfaceOptions)] [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Dst Blend", Float) = 0
        [Sub(SurfaceOptions)] [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlendAlpha("Src Blend Alpha", Float) = 1
        [Sub(SurfaceOptions)] [Enum(UnityEngine.Rendering.BlendMode)] _DstBlendAlpha("Dst Blend Alpha", Float) = 0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0 // 永不显示，由预设写入
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
            ZWrite [_ZWrite]
            ZTest [_ZTest]
            Cull [_Cull]
            ColorMask [_ColorMask]
            AlphaToMask [_AlphaToMask]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _ALPHAPREMULTIPLY_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half4  _EmissionColor;
                half   _Cutoff;
            CBUFFER_END

            TEXTURE2D(_BaseMap);     SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;

            #ifdef _ALPHATEST_ON
                clip(color.a - _Cutoff);
            #endif

            #ifdef _EMISSION
                color.rgb += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb * _EmissionColor.rgb;
            #endif

            #ifdef _ALPHAPREMULTIPLY_ON
                color.rgb *= color.a;
            #endif

                return color;
            }
            ENDHLSL
        }
    }

    CustomEditor "ShaderGUI_XUX"
    FallBack Off
}
