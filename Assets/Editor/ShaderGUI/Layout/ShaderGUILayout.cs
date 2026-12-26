using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 解析 Shader Properties 上的布局 Attribute，并画折叠组 / 条件显示。
/// 不注册 MaterialPropertyDrawer，避免和 LWGUI 的 MainDrawer 等重名。
///
/// 改折叠条外观：DrawMain、FullWidthRect
/// 改标题外观：Draw 里 Title 那段（高度默认 22，可用 [Title(名, 高度)]）
/// 改显示规则：IsVisible
/// 改 Attribute 解析：ParseAttributes
/// </summary>
public static class ShaderGUILayout
{
    public enum LogicalOperator
    {
        And,
        Or
    }

    public class ShowIfCond
    {
        public LogicalOperator logicalOperator = LogicalOperator.And;
        public string targetPropertyName;
        public CompareFunction compare = CompareFunction.Equal;
        public float value;
    }

    public class PropLayout
    {
        public MaterialProperty prop;
        public string displayName;
        public string groupName = "";
        public string keyword = "";
        public string conditionalKeyword = "";
        public bool isMain;
        public bool defaultExpand;
        public bool showToggle = true;
        public bool isAdvanced;
        public bool isAdvancedHeader;
        public bool isAdvancedHeaderProperty;
        public string advancedHeader = "Advanced";
        public bool isHidden;
        public bool isReadOnly;
        public string title;
        public float titleHeight = 22f;
        public string tooltip = "";
        public string helpbox = "";
        public List<ShowIfCond> showIfs = new List<ShowIfCond>();
        public PropLayout parent;
        public PropLayout advancedParent;
        public bool expanding;
        public bool advancedExpanding;
        public bool isToggleUI;
        public bool isHdr;
        public float spaceBefore;
        public string[] enumNames;
        public int[] enumValues;
    }

    static readonly Dictionary<string, string> CompareLut = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "Less", "Less" }, { "L", "Less" },
        { "Equal", "Equal" }, { "E", "Equal" },
        { "LessEqual", "LessEqual" }, { "LEqual", "LessEqual" }, { "LE", "LessEqual" },
        { "Greater", "Greater" }, { "G", "Greater" },
        { "NotEqual", "NotEqual" }, { "NEqual", "NotEqual" }, { "NE", "NotEqual" },
        { "GreaterEqual", "GreaterEqual" }, { "GEqual", "GreaterEqual" }, { "GE", "GreaterEqual" },
    };

    static readonly Dictionary<string, bool> Foldouts = new Dictionary<string, bool>();
    public static bool ShowHidden;

    public static List<PropLayout> Build(Material material, MaterialProperty[] props)
    {
        var list = new List<PropLayout>();
        var map = new Dictionary<string, PropLayout>();
        var shader = material.shader;
        var nameToIndex = new Dictionary<string, int>();
        int count = ShaderUtil.GetPropertyCount(shader);
        for (int i = 0; i < count; i++)
            nameToIndex[ShaderUtil.GetPropertyName(shader, i)] = i;

        foreach (var prop in props)
        {
            if (prop == null) continue;
            var layout = new PropLayout { prop = prop, displayName = prop.displayName };
            DecodeDisplayName(layout);
            if (nameToIndex.TryGetValue(prop.name, out int index))
                ParseAttributes(shader.GetPropertyAttributes(index), layout);
            list.Add(layout);
            map[prop.name] = layout;
        }

        var groupToMain = new Dictionary<string, PropLayout>();
        foreach (var layout in list)
        {
            if (layout.isMain && !string.IsNullOrEmpty(layout.groupName) && !groupToMain.ContainsKey(layout.groupName))
                groupToMain.Add(layout.groupName, layout);
        }

        foreach (var layout in list)
        {
            if (layout.isMain || string.IsNullOrEmpty(layout.groupName)) continue;
            string bestGroup = null;
            foreach (var groupName in groupToMain.Keys)
            {
                if (!layout.groupName.StartsWith(groupName, StringComparison.Ordinal)) continue;
                if (bestGroup == null || groupName.Length > bestGroup.Length)
                    bestGroup = groupName;
            }
            if (bestGroup == null) continue;
            layout.parent = groupToMain[bestGroup];
            if (layout.groupName.Length > bestGroup.Length)
            {
                layout.conditionalKeyword = layout.groupName.Substring(bestGroup.Length).ToUpperInvariant();
                layout.groupName = bestGroup;
            }
        }

        PropLayout last = null;
        PropLayout lastAdvancedHeader = null;
        foreach (var layout in list)
        {
            if (layout.isAdvanced)
            {
                if (last == null || !last.isAdvanced || layout.isAdvancedHeaderProperty
                    || (!string.IsNullOrEmpty(layout.advancedHeader) && last.advancedHeader != layout.advancedHeader))
                {
                    layout.isAdvancedHeader = true;
                    lastAdvancedHeader = layout;
                }
                else
                {
                    layout.advancedParent = lastAdvancedHeader;
                }
            }
            last = layout;
        }

        foreach (var layout in list)
        {
            if (layout.isMain)
            {
                string key = FoldKey(material, "main." + layout.groupName);
                if (!Foldouts.ContainsKey(key))
                    Foldouts[key] = layout.defaultExpand;
                layout.expanding = Foldouts[key];
            }
            if (layout.isAdvancedHeader)
            {
                string key = FoldKey(material, "adv." + layout.prop.name);
                if (!Foldouts.ContainsKey(key))
                    Foldouts[key] = false;
                layout.advancedExpanding = Foldouts[key];
            }
        }

        return list;
    }

    public static bool IsVisible(PropLayout layout, Material material, Dictionary<string, MaterialProperty> propMap)
    {
        if (layout.isHidden && !ShowHidden)
            return false;

        if (layout.parent != null && !layout.parent.expanding)
            return false;
        if (layout.parent != null && !IsVisible(layout.parent, material, propMap))
            return false;

        if (layout.advancedParent != null && !layout.advancedParent.advancedExpanding)
            return false;

        if (!string.IsNullOrEmpty(layout.conditionalKeyword)
            && !material.IsKeywordEnabled(layout.conditionalKeyword)
            && !material.IsKeywordEnabled(layout.conditionalKeyword.TrimStart('_')))
            return false;

        if (!EvaluateShowIf(layout, propMap))
            return false;

        return true;
    }

    public static void Draw(MaterialEditor editor, PropLayout layout, Material material)
    {
        if (layout.spaceBefore > 0f)
            EditorGUILayout.Space(layout.spaceBefore);

        if (!string.IsNullOrEmpty(layout.helpbox))
            EditorGUILayout.HelpBox(layout.helpbox, MessageType.Info);

        if (!string.IsNullOrEmpty(layout.title))
        {
            var titleRect = EditorGUILayout.GetControlRect(false, layout.titleHeight);
            var style = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 12,
            };
            GUI.Label(titleRect, layout.title, style);
        }

        if (layout.isAdvancedHeader && !layout.isAdvancedHeaderProperty)
        {
            var rect = EditorGUILayout.GetControlRect();
            bool exp = layout.advancedExpanding;
            layout.advancedExpanding = EditorGUI.Foldout(rect, exp, string.IsNullOrEmpty(layout.advancedHeader) ? "Advanced" : layout.advancedHeader, true);
            Foldouts[FoldKey(material, "adv." + layout.prop.name)] = layout.advancedExpanding;
            if (!layout.advancedExpanding)
                return;
        }

        var label = new GUIContent(layout.displayName, string.IsNullOrEmpty(layout.tooltip) ? layout.prop.name : layout.tooltip);
        bool enabled = GUI.enabled;
        if (layout.isReadOnly) GUI.enabled = false;

        int indent = EditorGUI.indentLevel;
        if (layout.parent != null) EditorGUI.indentLevel++;
        if (layout.advancedParent != null) EditorGUI.indentLevel++;

        if (layout.isMain)
            DrawMain(editor, layout, material, label);
        else if (layout.isAdvancedHeaderProperty)
            DrawAdvancedHeaderProperty(editor, layout, material, label);
        else
            DrawDefaultField(editor, layout, label);

        EditorGUI.indentLevel = indent;
        GUI.enabled = enabled;
    }

    static GUIStyle _mainFoldoutStyle;

    static GUIStyle MainFoldoutStyle => _mainFoldoutStyle ?? (_mainFoldoutStyle = new GUIStyle(EditorStyles.miniButton)
    {
        contentOffset = new Vector2(22f, 0f),
        fixedHeight = 0f,
        alignment = TextAnchor.MiddleLeft,
        font = EditorStyles.boldLabel.font,
        fontSize = EditorStyles.boldLabel.fontSize + 1,
        clipping = TextClipping.Clip,
    });

    static void DrawMain(MaterialEditor editor, PropLayout layout, Material material, GUIContent label)
    {
        // 用 Inspector 当前行宽，不要拉到 currentViewWidth（会超出滚动条）
        var rect = EditorGUILayout.GetControlRect(false, 27f);
        bool expanded = layout.expanding;
        bool hasToggle = layout.showToggle;
        bool toggle = layout.prop.floatValue > 0f;

        var toggleRect = new Rect(rect.x + 6f, rect.y + 7f, 13f, 13f);
        if (hasToggle && Event.current.type == EventType.MouseDown && Event.current.button == 0 && toggleRect.Contains(Event.current.mousePosition))
        {
            toggle = !toggle;
            Event.current.Use();
            GUI.changed = true;
        }

        Color bg = GUI.backgroundColor;
        GUI.backgroundColor = expanded ? Color.white : new Color(0.85f, 0.85f, 0.85f);
        if (GUI.Button(rect, label, MainFoldoutStyle))
        {
            expanded = !expanded;
            GUI.changed = false;
        }
        GUI.backgroundColor = bg;

        if (hasToggle)
            EditorGUI.Toggle(toggleRect, GUIContent.none, toggle);

        layout.expanding = expanded;
        Foldouts[FoldKey(material, "main." + layout.groupName)] = expanded;

        if (hasToggle && Math.Abs((toggle ? 1f : 0f) - layout.prop.floatValue) > 0.5f)
        {
            layout.prop.floatValue = toggle ? 1f : 0f;
            SetKeyword(editor.targets, GetKeyword(layout.keyword, layout.prop.name), toggle);
        }
    }

    static void DrawAdvancedHeaderProperty(MaterialEditor editor, PropLayout layout, Material material, GUIContent label)
    {
        var rect = EditorGUILayout.GetControlRect();
        layout.advancedExpanding = EditorGUI.Foldout(rect, layout.advancedExpanding, GUIContent.none, true);
        Foldouts[FoldKey(material, "adv." + layout.prop.name)] = layout.advancedExpanding;
        rect.xMin += 14f;
        DrawDefaultField(editor, layout, label, rect);
        if (!layout.advancedExpanding)
            return;
    }

    static void DrawDefaultField(MaterialEditor editor, PropLayout layout, GUIContent label, Rect? rect = null)
    {
        var prop = layout.prop;
        if (layout.enumNames != null && layout.enumNames.Length > 0)
        {
            DrawEnum(prop, label, layout.enumNames, layout.enumValues, rect);
            return;
        }
        if (layout.isToggleUI)
        {
            bool on = prop.floatValue > 0.5f;
            bool next = rect.HasValue ? EditorGUI.Toggle(rect.Value, label, on) : EditorGUILayout.Toggle(label, on);
            prop.floatValue = next ? 1f : 0f;
            return;
        }

        switch (prop.type)
        {
            case MaterialProperty.PropType.Texture:
                editor.TextureProperty(prop, label.text);
                break;
            case MaterialProperty.PropType.Range:
                if (rect.HasValue) editor.RangeProperty(rect.Value, prop, label.text);
                else editor.RangeProperty(prop, label.text);
                break;
            case MaterialProperty.PropType.Float:
            case MaterialProperty.PropType.Int:
                if (rect.HasValue) editor.FloatProperty(rect.Value, prop, label.text);
                else editor.FloatProperty(prop, label.text);
                break;
            case MaterialProperty.PropType.Color:
                if (rect.HasValue) editor.ColorProperty(rect.Value, prop, label.text);
                else editor.ColorProperty(prop, label.text);
                break;
            case MaterialProperty.PropType.Vector:
                if (rect.HasValue) editor.VectorProperty(rect.Value, prop, label.text);
                else editor.VectorProperty(prop, label.text);
                break;
            default:
                editor.DefaultShaderProperty(prop, label.text);
                break;
        }
    }

    static void DrawEnum(MaterialProperty prop, GUIContent label, string[] names, int[] values, Rect? rect)
    {
        int current = Mathf.RoundToInt(prop.floatValue);
        int index = 0;
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] == current)
            {
                index = i;
                break;
            }
        }
        int next = rect.HasValue
            ? EditorGUI.Popup(rect.Value, label, index, ToGuiContents(names))
            : EditorGUILayout.Popup(label, index, ToGuiContents(names));
        prop.floatValue = values[Mathf.Clamp(next, 0, values.Length - 1)];
    }

    static GUIContent[] ToGuiContents(string[] names)
    {
        var arr = new GUIContent[names.Length];
        for (int i = 0; i < names.Length; i++)
            arr[i] = new GUIContent(names[i]);
        return arr;
    }

    static bool EvaluateShowIf(PropLayout layout, Dictionary<string, MaterialProperty> propMap)
    {
        if (layout.showIfs.Count == 0) return true;
        bool result = true;
        bool first = true;
        foreach (var cond in layout.showIfs)
        {
            if (!propMap.TryGetValue(cond.targetPropertyName, out var target))
                continue;
            float targetValue = target.floatValue;
            bool cmp;
            switch (cond.compare)
            {
                case CompareFunction.Less: cmp = targetValue < cond.value; break;
                case CompareFunction.LessEqual: cmp = targetValue <= cond.value; break;
                case CompareFunction.Greater: cmp = targetValue > cond.value; break;
                case CompareFunction.NotEqual: cmp = !Mathf.Approximately(targetValue, cond.value); break;
                case CompareFunction.GreaterEqual: cmp = targetValue >= cond.value; break;
                default: cmp = Mathf.Approximately(targetValue, cond.value); break;
            }
            if (first)
            {
                result = cmp;
                first = false;
            }
            else if (cond.logicalOperator == LogicalOperator.Or) result |= cmp;
            else result &= cmp;
        }
        return result;
    }

    static void ParseAttributes(string[] attributes, PropLayout layout)
    {
        if (attributes == null) return;
        foreach (var raw in attributes)
        {
            if (string.IsNullOrEmpty(raw)) continue;
            SplitAttr(raw, out string name, out string[] args);
            switch (name)
            {
                case "Main":
                    layout.isMain = true;
                    layout.groupName = Arg(args, 0, layout.prop.name);
                    layout.keyword = Arg(args, 1, "");
                    layout.defaultExpand = Arg(args, 2, "off").Equals("on", StringComparison.OrdinalIgnoreCase);
                    layout.showToggle = !Arg(args, 3, "on").Equals("off", StringComparison.OrdinalIgnoreCase);
                    break;
                case "Sub":
                    layout.groupName = Arg(args, 0, "");
                    break;
                case "Title":
                    if (args.Length >= 2 && !IsFloat(args[1]))
                    {
                        layout.groupName = Arg(args, 0, "_");
                        layout.title = TitleText(Arg(args, 1, ""));
                        if (args.Length >= 3 && float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float h1))
                            layout.titleHeight = h1;
                    }
                    else
                    {
                        layout.title = TitleText(Arg(args, 0, ""));
                        if (args.Length >= 2 && float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float h0))
                            layout.titleHeight = h0;
                    }
                    break;
                case "SubTitle":
                    layout.groupName = Arg(args, 0, "");
                    layout.title = TitleText(Arg(args, 1, ""));
                    if (args.Length >= 3 && float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float h2))
                        layout.titleHeight = h2;
                    break;
                case "Tooltip":
                    layout.tooltip += JoinArgs(args) + "\n";
                    break;
                case "Helpbox":
                    layout.helpbox += JoinArgs(args) + "\n";
                    break;
                case "Advanced":
                    layout.isAdvanced = true;
                    if (args.Length > 0 && !string.IsNullOrEmpty(args[0]))
                        layout.advancedHeader = args[0];
                    break;
                case "AdvancedHeaderProperty":
                    layout.isAdvanced = true;
                    layout.isAdvancedHeaderProperty = true;
                    layout.isAdvancedHeader = true;
                    break;
                case "Hidden":
                    layout.isHidden = true;
                    break;
                case "ReadOnly":
                    layout.isReadOnly = true;
                    break;
                case "ShowIf":
                    ParseShowIf(args, layout);
                    break;
                case "Enum":
                    ParseEnum(args, layout);
                    break;
                case "ToggleUI":
                case "Toggle":
                    layout.isToggleUI = true;
                    break;
                case "HDR":
                    layout.isHdr = true;
                    break;
                case "Space":
                    if (args.Length > 0 && float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float sp))
                        layout.spaceBefore = sp;
                    else
                        layout.spaceBefore = 6f;
                    break;
            }
        }
        layout.tooltip = layout.tooltip.TrimEnd();
        layout.helpbox = layout.helpbox.TrimEnd();
        if (layout.groupName == "_") layout.groupName = "";
    }

    static void ParseEnum(string[] args, PropLayout layout)
    {
        if (args == null || args.Length == 0) return;
        if (args.Length == 1)
        {
            var type = FindEnumType(args[0]);
            if (type == null || !type.IsEnum) return;
            var names = Enum.GetNames(type);
            var raw = Enum.GetValues(type);
            layout.enumNames = names;
            layout.enumValues = new int[names.Length];
            for (int i = 0; i < names.Length; i++)
                layout.enumValues[i] = Convert.ToInt32(raw.GetValue(i));
            return;
        }

        int pairCount = args.Length / 2;
        layout.enumNames = new string[pairCount];
        layout.enumValues = new int[pairCount];
        for (int i = 0; i < pairCount; i++)
        {
            layout.enumNames[i] = args[i * 2];
            int.TryParse(args[i * 2 + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out layout.enumValues[i]);
        }
    }

    static Type FindEnumType(string typeName)
    {
        var direct = Type.GetType(typeName);
        if (direct != null) return direct;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = asm.GetType(typeName);
            if (t != null) return t;
        }
        return null;
    }

    static void ParseShowIf(string[] args, PropLayout layout)
    {
        if (args.Length < 3) return;
        int i = 0;
        var cond = new ShowIfCond();
        if (args[0].Equals("And", StringComparison.OrdinalIgnoreCase) || args[0].Equals("Or", StringComparison.OrdinalIgnoreCase))
        {
            cond.logicalOperator = args[0].Equals("Or", StringComparison.OrdinalIgnoreCase) ? LogicalOperator.Or : LogicalOperator.And;
            i = 1;
        }
        if (args.Length < i + 3) return;
        cond.targetPropertyName = args[i];
        if (!CompareLut.TryGetValue(args[i + 1], out string cmpName))
            cmpName = "Equal";
        cond.compare = (CompareFunction)Enum.Parse(typeof(CompareFunction), cmpName);
        float.TryParse(args[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out cond.value);
        layout.showIfs.Add(cond);
    }

    static void DecodeDisplayName(PropLayout layout)
    {
        string raw = layout.prop.displayName;
        int hash = raw.IndexOf('#');
        int pct = raw.IndexOf('%');
        int cut = raw.Length;
        if (hash >= 0) cut = Math.Min(cut, hash);
        if (pct >= 0) cut = Math.Min(cut, pct);
        layout.displayName = raw.Substring(0, cut);

        if (hash >= 0)
        {
            int end = pct > hash ? pct : raw.Length;
            layout.tooltip += raw.Substring(hash + 1, end - hash - 1) + "\n";
        }
        if (pct >= 0)
        {
            int end = hash > pct ? hash : raw.Length;
            layout.helpbox += raw.Substring(pct + 1, end - pct - 1) + "\n";
        }
    }

    static void SplitAttr(string raw, out string name, out string[] args)
    {
        int p = raw.IndexOf('(');
        if (p < 0)
        {
            name = raw.Trim();
            args = Array.Empty<string>();
            return;
        }
        name = raw.Substring(0, p).Trim();
        int end = raw.LastIndexOf(')');
        string inner = end > p ? raw.Substring(p + 1, end - p - 1) : raw.Substring(p + 1);
        args = SplitArgs(inner);
    }

    static string[] SplitArgs(string inner)
    {
        if (string.IsNullOrWhiteSpace(inner)) return Array.Empty<string>();
        var parts = inner.Split(',');
        for (int i = 0; i < parts.Length; i++)
            parts[i] = parts[i].Trim();
        return parts;
    }

    static string Arg(string[] args, int i, string fallback) => args != null && i < args.Length ? args[i] : fallback;

    static string JoinArgs(string[] args) => args == null || args.Length == 0 ? "" : string.Join(", ", args);

    static string TitleText(string header) => header == "SpaceLine" || header == "_" ? "" : header;

    static bool IsFloat(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    static string FoldKey(Material material, string id) => material.GetInstanceID() + ":" + id;

    public static string GetKeyword(string keyWord, string propName)
    {
        if (string.IsNullOrEmpty(keyWord) || keyWord == "__")
            return propName.ToUpperInvariant() + "_ON";
        return keyWord.ToUpperInvariant();
    }

    public static void SetKeyword(UnityEngine.Object[] materials, string keyWord, bool enable)
    {
        if (string.IsNullOrEmpty(keyWord) || keyWord == "_") return;
        foreach (Material m in materials)
        {
            if (enable) m.EnableKeyword(keyWord);
            else m.DisableKeyword(keyWord);
        }
    }

    public static void ApplyMainKeywords(Material material, List<PropLayout> layouts)
    {
        foreach (var layout in layouts)
        {
            if (!layout.isMain) continue;
            string kw = GetKeyword(layout.keyword, layout.prop.name);
            SetKeyword(new UnityEngine.Object[] { material }, kw, layout.prop.floatValue > 0f);
        }
    }
}
