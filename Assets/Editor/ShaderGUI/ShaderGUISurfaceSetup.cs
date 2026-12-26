using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 根据 _BlendPreset 写入 Src/Dst Blend、ZWrite、RenderQueue、Keyword。
/// 预设值必须和 shader 里 [Enum(Opaque,0, Cutout,1, ... Custom,6)] 一致。
///
/// 增删预设：改 enum + Apply 的 switch + shader 的 Enum。
/// Custom：不改写混合，方便手调；再选其它预设会重新套用。
/// </summary>
public static class ShaderGUISurfaceSetup
{
    public enum BlendPreset
    {
        Opaque = 0,
        Cutout = 1,
        Alpha = 2,
        Premultiply = 3,
        Additive = 4,
        Multiply = 5,
        Custom = 6,
    }

    const string KwSurfaceTransparent = "_SURFACE_TYPE_TRANSPARENT";
    const string KwAlphaTest = "_ALPHATEST_ON";
    const string KwAlphaPremultiply = "_ALPHAPREMULTIPLY_ON";
    const string KwAlphaModulate = "_ALPHAMODULATE_ON";

    public static BlendPreset GetPreset(Material material)
    {
        if (material != null && material.HasProperty("_BlendPreset"))
            return (BlendPreset)material.GetFloat("_BlendPreset");
        return BlendPreset.Opaque;
    }

    public static bool IsTransparentPreset(BlendPreset preset)
    {
        return preset == BlendPreset.Alpha
            || preset == BlendPreset.Premultiply
            || preset == BlendPreset.Additive
            || preset == BlendPreset.Multiply;
    }

    public static void Apply(Material material)
    {
        if (material == null)
            return;

        var preset = GetPreset(material);
        if (preset == BlendPreset.Custom)
            return;

        bool preserveSpecular = !material.HasProperty("_PreserveSpecular")
            || material.GetFloat("_PreserveSpecular") > 0.5f;

        bool alphaClip = preset == BlendPreset.Cutout
            || (material.HasProperty("_AlphaClip") && material.GetFloat("_AlphaClip") >= 0.5f);

        if (preset == BlendPreset.Opaque)
            alphaClip = material.HasProperty("_AlphaClip") && material.GetFloat("_AlphaClip") >= 0.5f;
        else if (preset == BlendPreset.Cutout)
            alphaClip = true;

        if (material.HasProperty("_AlphaClip"))
            material.SetFloat("_AlphaClip", alphaClip ? 1f : 0f);

        SetKeyword(material, KwAlphaTest, alphaClip);

        bool transparent = IsTransparentPreset(preset);
        SetKeyword(material, KwSurfaceTransparent, transparent);

        int renderQueue = material.shader.renderQueue;
        material.SetOverrideTag("RenderType", string.Empty);

        switch (preset)
        {
            case BlendPreset.Opaque:
            case BlendPreset.Cutout:
                SetBlend(material, BlendMode.One, BlendMode.Zero, BlendMode.One, BlendMode.Zero);
                SetZWrite(material, true);
                SetAlphaToMask(material, alphaClip);
                SetKeyword(material, KwAlphaPremultiply, false);
                SetKeyword(material, KwAlphaModulate, false);
                if (alphaClip)
                {
                    renderQueue = (int)RenderQueue.AlphaTest;
                    material.SetOverrideTag("RenderType", "TransparentCutout");
                }
                else
                {
                    renderQueue = (int)RenderQueue.Geometry;
                    material.SetOverrideTag("RenderType", "Opaque");
                }
                break;

            case BlendPreset.Alpha:
                ApplyTransparentBlend(material, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha,
                    BlendMode.One, BlendMode.OneMinusSrcAlpha, preserveSpecular);
                SetZWrite(material, false);
                SetAlphaToMask(material, false);
                SetKeyword(material, KwAlphaModulate, false);
                material.SetOverrideTag("RenderType", "Transparent");
                renderQueue = (int)RenderQueue.Transparent;
                break;

            case BlendPreset.Premultiply:
                ApplyTransparentBlend(material, BlendMode.One, BlendMode.OneMinusSrcAlpha,
                    BlendMode.One, BlendMode.OneMinusSrcAlpha, false);
                SetZWrite(material, false);
                SetAlphaToMask(material, false);
                SetKeyword(material, KwAlphaPremultiply, false);
                SetKeyword(material, KwAlphaModulate, false);
                material.SetOverrideTag("RenderType", "Transparent");
                renderQueue = (int)RenderQueue.Transparent;
                break;

            case BlendPreset.Additive:
                ApplyTransparentBlend(material, BlendMode.SrcAlpha, BlendMode.One,
                    BlendMode.One, BlendMode.One, preserveSpecular);
                SetZWrite(material, false);
                SetAlphaToMask(material, false);
                SetKeyword(material, KwAlphaModulate, false);
                material.SetOverrideTag("RenderType", "Transparent");
                renderQueue = (int)RenderQueue.Transparent;
                break;

            case BlendPreset.Multiply:
                SetBlend(material, BlendMode.DstColor, BlendMode.Zero, BlendMode.Zero, BlendMode.One);
                SetZWrite(material, false);
                SetAlphaToMask(material, false);
                SetKeyword(material, KwAlphaPremultiply, false);
                SetKeyword(material, KwAlphaModulate, true);
                material.SetOverrideTag("RenderType", "Transparent");
                renderQueue = (int)RenderQueue.Transparent;
                break;
        }

        if (renderQueue != material.renderQueue)
            material.renderQueue = renderQueue;
    }

    static void ApplyTransparentBlend(Material material, BlendMode srcRgb, BlendMode dstRgb,
        BlendMode srcA, BlendMode dstA, bool preserveSpecular)
    {
        if (preserveSpecular)
            srcRgb = BlendMode.One;
        SetBlend(material, srcRgb, dstRgb, srcA, dstA);
        SetKeyword(material, KwAlphaPremultiply, preserveSpecular);
    }

    static void SetBlend(Material material, BlendMode srcRgb, BlendMode dstRgb, BlendMode srcA, BlendMode dstA)
    {
        if (material.HasProperty("_SrcBlend"))
            material.SetFloat("_SrcBlend", (float)srcRgb);
        if (material.HasProperty("_DstBlend"))
            material.SetFloat("_DstBlend", (float)dstRgb);
        if (material.HasProperty("_SrcBlendAlpha"))
            material.SetFloat("_SrcBlendAlpha", (float)srcA);
        if (material.HasProperty("_DstBlendAlpha"))
            material.SetFloat("_DstBlendAlpha", (float)dstA);
    }

    static void SetZWrite(Material material, bool enabled)
    {
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", enabled ? 1f : 0f);
    }

    static void SetAlphaToMask(Material material, bool enabled)
    {
        if (material.HasProperty("_AlphaToMask"))
            material.SetFloat("_AlphaToMask", enabled ? 1f : 0f);
    }

    static void SetKeyword(Material material, string keyword, bool enabled)
    {
        if (enabled)
            material.EnableKeyword(keyword);
        else
            material.DisableKeyword(keyword);
    }
}
