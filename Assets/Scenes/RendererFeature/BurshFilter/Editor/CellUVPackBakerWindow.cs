#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

public class CellUVPackBakerWindow : EditorWindow
{
    CellUVPackBaker.Settings m_Settings = new CellUVPackBaker.Settings();
    string m_OutputPath = "Assets/Scenes/RendererFeature/BurshFilter/CellUVPacked.png";
    bool m_ExportPng = true;
    Vector2 m_Scroll;
    string m_LastInfo = "";
    bool m_ShowHelp = true;

    [MenuItem("Tools/BurshFilter/Bake Packed Cell UV")]
    static void Open()
    {
        GetWindow<CellUVPackBakerWindow>("Packed Cell UV");
    }

    void OnGUI()
    {
        m_Scroll = EditorGUILayout.BeginScrollView(m_Scroll);
        EditorGUILayout.HelpBox(
            "无重叠装箱。写出 CellUV：RG=局部UV，BA=相对本格的中心。",
            MessageType.Info);

        m_Settings.resolution = EditorGUILayout.IntPopup(
            new GUIContent("Resolution", "画布边长（像素）。图章按环面放置，所以贴图是四方连续的。"),
            m_Settings.resolution,
            new[] { new GUIContent("128"), new GUIContent("256"), new GUIContent("512"), new GUIContent("1024") },
            new[] { 128, 256, 512, 1024});
        m_Settings.maxHalfSize = EditorGUILayout.IntSlider(
            new GUIContent("Max Half Size", "最大图章的半宽（像素）。完整边长约是它的 2 倍，先放大块再填小块。"),
            m_Settings.maxHalfSize, 8, 128);
        m_Settings.minHalfSize = EditorGUILayout.IntSlider(
            new GUIContent("Min Half Size", "最小图章半宽。越小越能塞进缝隙，覆盖率更高，碎块也更多。"),
            m_Settings.minHalfSize, 1, 32);
        m_Settings.sizeStep = EditorGUILayout.Slider(
            new GUIContent("Size Step", "每一档尺寸相对上一档的比例。越小档位越多，填缝更细，烘培更慢。"),
            m_Settings.sizeStep, 0.55f, 0.9f);
        m_Settings.aspectRange = EditorGUILayout.Vector2Field(
            new GUIContent("Aspect Range", "X = 局部半宽倍率，Y = 局部半高倍率。相对当前档 Max/Min Half。例如 (1, 0.3) 是横条，(0.3, 1) 是竖条。"),
            m_Settings.aspectRange);
        m_Settings.angleRangeDeg = EditorGUILayout.Slider(
            new GUIContent("Angle Range", "随机旋转半幅（度）。180 = ±180° 任意朝向；减小会更整齐。"),
            m_Settings.angleRangeDeg, 0f, 180f);
        m_Settings.attemptsPerLevel = EditorGUILayout.IntSlider(
            new GUIContent("Attempts / Level", "每一档尺寸的尝试次数。越大覆盖率通常越高，但更耗时。"),
            m_Settings.attemptsPerLevel, 50, 4000);
        m_Settings.seed = EditorGUILayout.IntField(
            new GUIContent("Seed", "随机种子。相同参数 + 相同 Seed 会得到同一张图。"),
            m_Settings.seed);
        m_ExportPng = EditorGUILayout.Toggle(
            new GUIContent("Export As PNG", "勾选：写出 .png（线性 RGBA8，无压缩，Point+Repeat）。不勾选：写出内置 .asset（RGBAHalf，精度更高）。"),
            m_ExportPng);
        m_OutputPath = EditorGUILayout.TextField(
            new GUIContent("Output", "CellUV 输出路径（扩展名 .png 或 .asset）。"),
            m_OutputPath);

        EditorGUILayout.Space();
        if (GUILayout.Button("Bake", GUILayout.Height(28)))
        {
            m_LastInfo = BakeToAsset(m_Settings, m_OutputPath, m_ExportPng);
        }

        if (!string.IsNullOrEmpty(m_LastInfo))
            EditorGUILayout.HelpBox(m_LastInfo, MessageType.None);

        DrawHelpPanel();

        EditorGUILayout.EndScrollView();
    }

    void DrawHelpPanel()
    {
        EditorGUILayout.Space(10);
        m_ShowHelp = EditorGUILayout.BeginFoldoutHeaderGroup(m_ShowHelp, "参数说明");
        if (m_ShowHelp)
        {
            EditorGUILayout.HelpBox(
                "CellUV：R/G = 局部 0–1，B/A = 相对本格的中心（[-1,2]→[0,1]）。\n" +
                "规则：图章互不重叠；从大到小放置；环面四方连续。",
                MessageType.Info);

            DrawParamHelp("Resolution", "输出贴图边长（像素）。256 更轻、格子更粗；512/1024 适合预览；2048 更细、更慢。贴图按环面放置，所以是四方连续的。");
            DrawParamHelp("Max Half Size", "最大一档图章的基准半边（像素）。再分别乘 Aspect Range 的 X/Y 得到半宽/半高。建议乘完后不超过分辨率的 1/4。");
            DrawParamHelp("Min Half Size", "最小图章半宽。越小越能塞进缝隙、覆盖率越高，碎 cell 也越多。");
            DrawParamHelp("Size Step", "每一档尺寸相对上一档的比例。例如 0.68 表示下一档约为上一档的 68%。越小档位越密、蓝洞越少、烘培越慢。");
            DrawParamHelp("Aspect Range", "X = 局部半宽倍率，Y = 局部半高倍率，乘在当前档的 Half Size 上。(1, 1) 为正方形；(1, 0.3) 为横条；(0.3, 1) 为竖条。旋转由 Angle Range 另算。");
            DrawParamHelp("Angle Range", "随机旋转的半幅（度）。180 = ±180° 任意朝向；减小会更整齐；0 = 轴对齐。");
            DrawParamHelp("Attempts / Level", "每个尺寸档位的随机试放次数。越大通常覆盖率越高，耗时近似按比例增加。");
            DrawParamHelp("Seed", "随机种子。参数不变时，相同 Seed 会烘出同一张图。只影响位置和角度。");
            DrawParamHelp("Output", "CellUV 路径。PNG 重复 Bake 覆盖文件；.asset 覆盖像素并保留 GUID。");

            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(
                "预览：把 CellUVPackPreview 材质赋给 Quad。Packed = RG 渐变 + 蓝洞；Repeat2x2 用来检查贴图四边是否接上。",
                MessageType.None);
        }

        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    static void DrawParamHelp(string title, string body)
    {
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        EditorGUILayout.LabelField(body, EditorStyles.wordWrappedMiniLabel);
    }

    public static string BakeToAsset(CellUVPackBaker.Settings settings, string path, bool exportPng = true)
    {
        try
        {
            EditorUtility.DisplayProgressBar("Packed Cell UV", "Placing stamps…", 0.2f);
            var result = CellUVPackBaker.Bake(settings);

            EditorUtility.DisplayProgressBar("Packed Cell UV", "Writing assets…", 0.85f);
            bool asPng = exportPng || IsPngPath(path);
            if (asPng)
            {
                if (!IsPngPath(path))
                    path = Path.ChangeExtension(path, ".png");
                WriteOrReplacePng(path, result.texture);
                Object.DestroyImmediate(result.texture);
            }
            else
            {
                if (IsPngPath(path))
                    path = Path.ChangeExtension(path, ".asset");
                WriteOrReplaceTexture(path, result.texture);
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Selection.activeObject = tex;
            string info = $"stamps={result.stampCount}, coverage={result.coverage:P2}\nUV={path}";
            Debug.Log("[CellUVPack] " + info);
            return info;
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    static bool IsPngPath(string path)
    {
        return path != null && path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase);
    }

    static Texture2D ToLinearRgba32(Texture2D source)
    {
        int w = source.width;
        int h = source.height;
        var colors = source.GetPixels();
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat,
            anisoLevel = 0
        };
        tex.SetPixels(colors);
        tex.Apply(false, false);
        return tex;
    }

    static void WriteOrReplacePng(string assetPath, Texture2D sourceHalf)
    {
        string fullPath = Path.GetFullPath(assetPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath) ?? ".");

        var rgba = ToLinearRgba32(sourceHalf);
        File.WriteAllBytes(fullPath, rgba.EncodeToPNG());
        Object.DestroyImmediate(rgba);

        AssetDatabase.ImportAsset(assetPath);
        ConfigureDataTextureImporter(assetPath);
    }

    static void ConfigureDataTextureImporter(string assetPath)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
            return;

        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = false;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.SaveAndReimport();
    }

    static void WriteOrReplaceTexture(string path, Texture2D source)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null)
        {
            // 覆盖已有 .asset，材质引用不用重拖。
            EditorUtility.CopySerialized(source, existing);
            Object.DestroyImmediate(source);
            existing.filterMode = FilterMode.Point;
            existing.wrapMode = TextureWrapMode.Repeat;
            EditorUtility.SetDirty(existing);
        }
        else
        {
            AssetDatabase.CreateAsset(source, path);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(path);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex != null)
        {
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Repeat;
            EditorUtility.SetDirty(tex);
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
