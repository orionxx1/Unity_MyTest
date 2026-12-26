using System.IO;
using UnityEditor;
using UnityEngine;

namespace RampTools
{
/// <summary>
/// 独立 Ramp 贴图编辑器：创建 / 选择 / 编辑 / 保存 Ramp PNG。
/// 曲线数据写在贴图 .meta 的 userData，像素由 Gradient 烘焙。不依赖 LWGUI。
/// </summary>
public class RampEditorWindow : EditorWindow
{
    const string PrefRootPath = "RampEditor.RootPath";
    const string PrefFileName = "RampEditor.DefaultFileName";
    const string PrefWidth = "RampEditor.Width";
    const string PrefLinear = "RampEditor.Linear";
    const string PrefTimeRange = "RampEditor.TimeRange";
    const string PrefChannelMask = "RampEditor.ChannelMask";
    const string PrefTextureGuid = "RampEditor.TextureGuid";

    static GUIContent _iconAdd;
    static GUIContent _iconEdit;
    static GUIContent _iconDiscard;
    static GUIContent _iconSave;

    static GUIContent IconAdd => _iconAdd ??= new GUIContent(EditorGUIUtility.IconContent("d_Toolbar Plus").image, "新建 Ramp");
    static GUIContent IconEdit => _iconEdit ??= new GUIContent(EditorGUIUtility.IconContent("editicon.sml").image, "打开 Gradient 编辑器");
    static GUIContent IconDiscard => _iconDiscard ??= new GUIContent(EditorGUIUtility.IconContent("d_TreeEditor.Refresh").image, "丢弃未保存修改");
    static GUIContent IconSave => _iconSave ??= new GUIContent(EditorGUIUtility.IconContent("SaveActive").image, "保存到磁盘");

    Texture2D _texture;
    LwguiGradient _gradient;
    bool _isDirty;
    bool _hasGradientData;
    Vector2 _listScroll;
    string _status = "选择或新建一张 Ramp 贴图。";

    string _rootPath;
    string _defaultFileName;
    int _width;
    bool _linear;
    LwguiGradient.GradientTimeRange _timeRange;
    LwguiGradient.ChannelMask _viewChannelMask;

    [MenuItem("Tools/Ramp 编辑器")]
    public static void Open()
    {
        var window = GetWindow<RampEditorWindow>("Ramp 编辑器");
        window.minSize = new Vector2(420, 360);
        window.Show();
    }

    [MenuItem("Assets/在 Ramp 编辑器中打开", true)]
    static bool ValidateOpenFromSelection()
    {
        return Selection.activeObject is Texture2D;
    }

    [MenuItem("Assets/在 Ramp 编辑器中打开")]
    static void OpenFromSelection()
    {
        Open();
        var window = GetWindow<RampEditorWindow>();
        window.LoadTexture(Selection.activeObject as Texture2D);
    }

    void OnEnable()
    {
        _rootPath = EditorPrefs.GetString(PrefRootPath, "Assets");
        _defaultFileName = EditorPrefs.GetString(PrefFileName, "RampMap");
        _width = Mathf.Max(2, EditorPrefs.GetInt(PrefWidth, 512));
        _linear = EditorPrefs.GetBool(PrefLinear, false);
        _timeRange = (LwguiGradient.GradientTimeRange)EditorPrefs.GetInt(PrefTimeRange, (int)LwguiGradient.GradientTimeRange.One);
        _viewChannelMask = (LwguiGradient.ChannelMask)EditorPrefs.GetInt(PrefChannelMask, (int)LwguiGradient.ChannelMask.All);

        var guid = EditorPrefs.GetString(PrefTextureGuid, string.Empty);
        if (!string.IsNullOrEmpty(guid))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            LoadTexture(AssetDatabase.LoadAssetAtPath<Texture2D>(path), false);
        }
    }

    void OnDisable()
    {
        SavePrefs();
        LwguiGradientWindow.CloseWindow();
    }

    void SavePrefs()
    {
        EditorPrefs.SetString(PrefRootPath, _rootPath);
        EditorPrefs.SetString(PrefFileName, _defaultFileName);
        EditorPrefs.SetInt(PrefWidth, _width);
        EditorPrefs.SetBool(PrefLinear, _linear);
        EditorPrefs.SetInt(PrefTimeRange, (int)_timeRange);
        EditorPrefs.SetInt(PrefChannelMask, (int)_viewChannelMask);
        if (_texture != null)
            EditorPrefs.SetString(PrefTextureGuid, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_texture)));
    }

    void OnGUI()
    {
        DrawSettings();
        EditorGUILayout.Space(6);
        DrawTextureRow();
        DrawPreview();
        DrawButtons();
        DrawHint();
        EditorGUILayout.Space(8);
        DrawRampList();

        if (!string.IsNullOrEmpty(_status))
            EditorGUILayout.HelpBox(_status, _isDirty ? MessageType.Warning : MessageType.Info);
    }

    void DrawSettings()
    {
        EditorGUILayout.LabelField("存储设置", EditorStyles.boldLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUI.BeginChangeCheck();
            _rootPath = EditorGUILayout.TextField("根目录", _rootPath);
            if (GUILayout.Button("…", GUILayout.Width(28)))
            {
                var start = Directory.Exists(_rootPath) ? _rootPath : "Assets";
                var picked = EditorUtility.OpenFolderPanel("选择 Ramp 根目录", start, "");
                if (!string.IsNullOrEmpty(picked) && picked.Replace('\\', '/').Contains(Application.dataPath.Replace('\\', '/')))
                    _rootPath = "Assets" + picked.Replace('\\', '/').Substring(Application.dataPath.Replace('\\', '/').Length);
                else if (!string.IsNullOrEmpty(picked))
                    EditorUtility.DisplayDialog("无效路径", "请选择工程 Assets 下的目录。", "OK");
            }
            if (EditorGUI.EndChangeCheck())
                SavePrefs();
        }

        EditorGUI.BeginChangeCheck();
        _defaultFileName = EditorGUILayout.TextField("默认文件名", _defaultFileName);
        _width = EditorGUILayout.IntSlider("宽度", _width, 2, 4096);
        if (EditorGUI.EndChangeCheck())
            SavePrefs();

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUI.BeginChangeCheck();
            _linear = EditorGUILayout.ToggleLeft("Linear（关闭 = sRGB）", _linear, GUILayout.Width(180));
            _timeRange = (LwguiGradient.GradientTimeRange)EditorGUILayout.EnumPopup("横轴范围", _timeRange);
            _viewChannelMask = (LwguiGradient.ChannelMask)EditorGUILayout.EnumFlagsField("通道", _viewChannelMask);
            if (EditorGUI.EndChangeCheck())
                SavePrefs();
        }
    }

    void DrawTextureRow()
    {
        EditorGUILayout.LabelField("当前 Ramp", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        var next = (Texture2D)EditorGUILayout.ObjectField("贴图", _texture, typeof(Texture2D), false);
        if (EditorGUI.EndChangeCheck())
            LoadTexture(next);
    }

    void DrawPreview()
    {
        var rect = GUILayoutUtility.GetRect(16, 36, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(rect, new Color(0.12f, 0.12f, 0.12f));
        var inner = new Rect(rect.x + 2, rect.y + 2, rect.width - 4, rect.height - 4);

        if (_hasGradientData && _gradient != null)
        {
            LwguiGradientEditorHelper.DrawGradientWithSeparateAlphaChannel(
                inner,
                _gradient,
                _linear ? ColorSpace.Linear : ColorSpace.Gamma,
                _viewChannelMask);
        }
        else if (_texture != null)
        {
            EditorGUI.DrawPreviewTexture(inner, _texture, null, ScaleMode.StretchToFill);
        }
        else
        {
            EditorGUI.LabelField(inner, "无预览", EditorStyles.centeredGreyMiniLabel);
        }
    }

    void DrawButtons()
    {
        var colorSpace = _linear ? ColorSpace.Linear : ColorSpace.Gamma;
        using (new EditorGUILayout.HorizontalScope())
        {
            var buttonRect = GUILayoutUtility.GetRect(16, EditorGUIUtility.singleLineHeight * 1.4f, GUILayout.ExpandWidth(true));
            var w = buttonRect.width * 0.25f;
            var editRect = new Rect(buttonRect.x, buttonRect.y, w, buttonRect.height);
            var saveRect = new Rect(buttonRect.x + w, buttonRect.y, w, buttonRect.height);
            var addRect = new Rect(buttonRect.x + w * 2, buttonRect.y, w, buttonRect.height);
            var discardRect = new Rect(buttonRect.x + w * 3, buttonRect.y, w, buttonRect.height);

            EditorGUI.BeginChangeCheck();
            var shouldCreate = false;
            LwguiGradientEditorHelper.GradientEditButton(editRect, IconEdit, _gradient ?? new LwguiGradient(), colorSpace, _viewChannelMask, _timeRange, () =>
            {
                if (_texture == null)
                {
                    shouldCreate = true;
                    Event.current.Use();
                    return false;
                }

                if (!_hasGradientData)
                {
                    _status = "这张贴图没有 Ramp 曲线数据（.meta 丢失或不是本工具创建的）。请先点「转为可编辑 Ramp」。";
                    Event.current.Use();
                    return false;
                }

                return true;
            });
            if (EditorGUI.EndChangeCheck() && LwguiGradientWindow.visible)
            {
                _gradient = LwguiGradientWindow.instance.lwguiGradient;
                ApplyGradientToTexture(false);
            }

            var saveColor = GUI.color;
            if (_isDirty) GUI.color = Color.yellow;
            if (GUI.Button(saveRect, IconSave))
                SaveToDisk();
            GUI.color = saveColor;

            if (GUI.Button(addRect, IconAdd) || shouldCreate)
                CreateNewRamp();

            using (new EditorGUI.DisabledScope(!_isDirty))
            {
                if (GUI.Button(discardRect, IconDiscard))
                    DiscardChanges();
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(_texture == null || _hasGradientData))
            {
                if (GUILayout.Button("转为可编辑 Ramp"))
                    ConvertCurrentTextureToRamp();
            }

            if (GUILayout.Button("在 Project 中选中"))
            {
                if (_texture != null)
                {
                    EditorGUIUtility.PingObject(_texture);
                    Selection.activeObject = _texture;
                }
            }
        }
    }

    void DrawHint()
    {
        EditorGUILayout.HelpBox(
            "Gradient 是曲线数据，Ramp 是烘焙出来的 Texture2D。\n" +
            "点编辑会打开 Gradient 窗口改 RGBA 四条曲线；保存时写成贴图像素，曲线写进 .meta。\n" +
            "移动或复制 Ramp 时必须带着 .meta。未保存时保存按钮为黄色。",
            MessageType.None);
    }

    void DrawRampList()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("根目录下的 Ramp", EditorStyles.boldLabel);
            if (GUILayout.Button("刷新", GUILayout.Width(60)))
                Repaint();
        }

        if (!AssetDatabase.IsValidFolder(_rootPath))
        {
            EditorGUILayout.HelpBox("根目录不存在：" + _rootPath, MessageType.Warning);
            return;
        }

        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { _rootPath });
        _listScroll = EditorGUILayout.BeginScrollView(_listScroll, GUILayout.MinHeight(120));
        var any = false;
        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path);
            if (importer == null || !RampHelper.HasGradient(importer))
                continue;

            any = true;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null)
                continue;

            using (new EditorGUILayout.HorizontalScope())
            {
                var preview = GUILayoutUtility.GetRect(120, 18, GUILayout.ExpandWidth(true));
                EditorGUI.DrawPreviewTexture(preview, tex);
                var selected = _texture == tex;
                if (GUILayout.Toggle(selected, tex.name, "Button", GUILayout.Width(180)) && !selected)
                    LoadTexture(tex);
            }
        }

        if (!any)
            EditorGUILayout.LabelField("没有带曲线数据的 Ramp。点「+」新建，或把已有贴图「转为可编辑 Ramp」。", EditorStyles.miniLabel);

        EditorGUILayout.EndScrollView();
    }

    void LoadTexture(Texture2D texture, bool updateStatus = true)
    {
        LwguiGradientWindow.CloseWindow();
        _texture = texture;
        _gradient = null;
        _isDirty = false;
        _hasGradientData = false;

        if (texture == null)
        {
            if (updateStatus) _status = "未选择贴图。";
            return;
        }

        var path = AssetDatabase.GetAssetPath(texture);
        var importer = AssetImporter.GetAtPath(path);
        if (importer != null && RampHelper.HasGradient(importer))
        {
            _gradient = RampHelper.GetGradientFromTexture(texture, out _isDirty);
            _hasGradientData = _gradient != null;
            if (updateStatus)
                _status = _isDirty ? "有未保存的曲线修改。" : path;
        }
        else
        {
            if (updateStatus)
                _status = path + "\n没有 Ramp 曲线数据。可预览贴图，或点「转为可编辑 Ramp」写入 .meta。";
        }

        SavePrefs();
        Repaint();
    }

    void CreateNewRamp()
    {
        if (!_rootPath.StartsWith("Assets"))
        {
            EditorUtility.DisplayDialog("无效路径", "根目录必须以 Assets 开头。", "OK");
            return;
        }

        if (!Directory.Exists(RampHelper.projectPath + _rootPath))
            Directory.CreateDirectory(RampHelper.projectPath + _rootPath);

        var absPath = EditorUtility.SaveFilePanel("创建 Ramp 贴图", _rootPath, _defaultFileName, "png");
        if (string.IsNullOrEmpty(absPath))
            return;

        var projectRoot = RampHelper.projectPath;
        if (!absPath.Replace('\\', '/').StartsWith((projectRoot + _rootPath).Replace('\\', '/')))
        {
            EditorUtility.DisplayDialog("无效路径", "请保存到 " + _rootPath + " 或其子目录。", "OK");
            return;
        }

        var unityPath = absPath.Replace('\\', '/').Substring(projectRoot.Replace('\\', '/').Length);
        RampHelper.CreateAndSaveNewGradientTexture(_width, 2, unityPath, _linear);
        LoadTexture(AssetDatabase.LoadAssetAtPath<Texture2D>(unityPath));
        _status = "已创建：" + unityPath;
    }

    void ConvertCurrentTextureToRamp()
    {
        if (_texture == null)
            return;

        var path = AssetDatabase.GetAssetPath(_texture);
        if (string.IsNullOrEmpty(path))
            return;

        if (!EditorUtility.DisplayDialog(
                "转为可编辑 Ramp",
                "会把当前贴图的横向颜色采样成曲线，写入 .meta，并按曲线重新烘焙像素。\n建议先备份。继续？",
                "继续",
                "取消"))
            return;

        var sampled = SampleTextureAsGradient(_texture) ?? new LwguiGradient();
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.isReadable = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.sRGBTexture = !_linear;
            importer.SaveAndReimport();
            _texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        RampHelper.SetGradientToTexture(_texture, sampled, true);
        LoadTexture(_texture);
        _status = "已写入曲线数据：" + path;
    }

    static LwguiGradient SampleTextureAsGradient(Texture2D texture)
    {
        Texture2D readable = texture;
        var createdTemp = false;
        if (!texture.isReadable)
        {
            var path = AssetDatabase.GetAssetPath(texture);
            var bytes = File.ReadAllBytes(RampHelper.projectPath + path);
            readable = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!readable.LoadImage(bytes))
                return null;
            createdTemp = true;
        }

        const int sampleCount = 8;
        var colors = new Color[sampleCount];
        var times = new float[sampleCount];
        var w = Mathf.Max(1, readable.width);
        var y = readable.height / 2;
        for (int i = 0; i < sampleCount; i++)
        {
            var t = sampleCount == 1 ? 0f : i / (float)(sampleCount - 1);
            var x = Mathf.Clamp(Mathf.RoundToInt(t * (w - 1)), 0, w - 1);
            times[i] = t;
            colors[i] = readable.GetPixel(x, y);
        }

        if (createdTemp)
            DestroyImmediate(readable);

        var gradient = new LwguiGradient(colors, times);
        gradient.SetLinearTangentMode();
        return gradient;
    }

    void ApplyGradientToTexture(bool saveToDisk)
    {
        if (_texture == null || _gradient == null)
            return;

        RampHelper.SetGradientToTexture(_texture, _gradient, saveToDisk);
        _isDirty = !saveToDisk;
        _hasGradientData = true;
        _status = saveToDisk ? "已保存：" + AssetDatabase.GetAssetPath(_texture) : "已写入预览（未保存到磁盘）。";
        Repaint();
    }

    void SaveToDisk()
    {
        if (_texture == null || !_hasGradientData || _gradient == null)
        {
            _status = "没有可保存的 Ramp。";
            return;
        }

        ApplyGradientToTexture(true);
    }

    void DiscardChanges()
    {
        if (_texture == null)
            return;

        LwguiGradientWindow.CloseWindow();
        _gradient = RampHelper.GetGradientFromTexture(_texture, out _, true);
        if (_gradient != null)
            RampHelper.SetGradientToTexture(_texture, _gradient, true);
        LoadTexture(_texture);
        _status = "已丢弃未保存修改。";
    }
}
}
