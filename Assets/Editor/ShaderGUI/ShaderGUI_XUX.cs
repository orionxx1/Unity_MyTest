using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 自定义材质面板。Shader 末尾：CustomEditor "ShaderGUI_XUX"
///
/// 按 Properties 顺序绘制；[Main]/[Sub]/[ShowIf]/[Enum] 等由 ShaderGUILayout 解析。
/// 改 _BlendPreset / _AlphaClip / _PreserveSpecular 时才套用 ShaderGUISurfaceSetup，避免冲掉手改的 SrcBlend。
/// </summary>
public class ShaderGUI_XUX : ShaderGUI
{
    public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
    {
        var material = materialEditor.target as Material;
        if (material == null)
            return;

        float preset = GetFloat(properties, "_BlendPreset");
        float clip = GetFloat(properties, "_AlphaClip");
        float preserve = GetFloat(properties, "_PreserveSpecular");

        EditorGUILayout.Space(4);
        ShaderGUILayout.ShowHidden = EditorGUILayout.ToggleLeft("显示 Hidden 属性", ShaderGUILayout.ShowHidden);
        DrawProperties(materialEditor, material, properties);

        bool presetChanged = !Mathf.Approximately(preset, GetFloat(properties, "_BlendPreset"))
            || !Mathf.Approximately(clip, GetFloat(properties, "_AlphaClip"))
            || !Mathf.Approximately(preserve, GetFloat(properties, "_PreserveSpecular"));
        if (presetChanged)
        {
            ShaderGUISurfaceSetup.Apply(material);
            foreach (var obj in materialEditor.targets)
                EditorUtility.SetDirty(obj);
        }

        if (ShaderGUISurfaceSetup.GetPreset(material) == ShaderGUISurfaceSetup.BlendPreset.Custom)
            EditorGUILayout.HelpBox("Custom：不会自动改写混合状态。再选其它预设会重新套用。", MessageType.Info);

        EditorGUI.BeginChangeCheck();
        EditorGUILayout.Space(8);
        materialEditor.RenderQueueField();
        materialEditor.EnableInstancingField();
        materialEditor.DoubleSidedGIField();
        if (EditorGUI.EndChangeCheck() || presetChanged)
        {
            SetMaterialKeywords(material);
            foreach (var obj in materialEditor.targets)
                EditorUtility.SetDirty(obj);
        }
        else
        {
            SetMaterialKeywords(material);
        }
    }

    void DrawProperties(MaterialEditor materialEditor, Material material, MaterialProperty[] properties)
    {
        var layouts = ShaderGUILayout.Build(material, properties);
        var propMap = new Dictionary<string, MaterialProperty>();
        foreach (var prop in properties)
        {
            if (prop != null)
                propMap[prop.name] = prop;
        }

        foreach (var layout in layouts)
        {
            if (layout.prop == null)
                continue;
            if ((layout.prop.flags & MaterialProperty.PropFlags.HideInInspector) != 0 && !layout.isHidden)
                continue;
            if (!ShaderGUILayout.IsVisible(layout, material, propMap))
                continue;

            ShaderGUILayout.Draw(materialEditor, layout, material);
        }

        ShaderGUILayout.ApplyMainKeywords(material, layouts);
    }

    public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
    {
        base.AssignNewShaderToMaterial(material, oldShader, newShader);
        ShaderGUISurfaceSetup.Apply(material);
        var props = MaterialEditor.GetMaterialProperties(new Object[] { material });
        ShaderGUILayout.ApplyMainKeywords(material, ShaderGUILayout.Build(material, props));
        SetMaterialKeywords(material);
    }

    static float GetFloat(MaterialProperty[] properties, string name)
    {
        var prop = FindProperty(name, properties, false);
        return prop != null ? prop.floatValue : 0f;
    }

    static void SetMaterialKeywords(Material material)
    {
        if (material.HasProperty("_AlphaClip"))
            SetKeyword(material, "_ALPHATEST_ON", material.GetFloat("_AlphaClip") >= 0.5f);

        bool hasNormal = material.HasProperty("_NormalMap") && material.GetTexture("_NormalMap") != null;
        SetKeyword(material, "_NORMALMAP", hasNormal);

        bool hasEmissionMap = material.HasProperty("_EmissionMap") && material.GetTexture("_EmissionMap") != null;
        bool hasEmissionColor = material.HasProperty("_EmissionColor")
            && material.GetColor("_EmissionColor").maxColorComponent > 0f;
        SetKeyword(material, "_EMISSION", hasEmissionMap || hasEmissionColor);
    }

    static void SetKeyword(Material material, string keyword, bool enabled)
    {
        if (enabled) material.EnableKeyword(keyword);
        else material.DisableKeyword(keyword);
    }
}
