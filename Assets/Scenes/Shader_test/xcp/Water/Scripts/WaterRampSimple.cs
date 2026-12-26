using System.IO;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteInEditMode]
public class WaterRampSimple : MonoBehaviour
{
    public Gradient AbsorptionRamp = new Gradient
    {
        colorKeys = new GradientColorKey[]
        {
            new GradientColorKey(Color.white, 0f),
            new GradientColorKey(Color.blue, 0.15f),
            new GradientColorKey(new Color(0f, 0f, 0.5f), 0.75f),
            new GradientColorKey(Color.black, 1f)
        }
    };

    public Gradient ScatterRamp = new Gradient
    {
        colorKeys = new GradientColorKey[]
        {
            new GradientColorKey(Color.black, 0f),
            new GradientColorKey(Color.cyan, 1f)
        }
    };

    [Header("Ramp 设置")]
    public int RampWidth = 128;
    public string RampTextureProperty = "_RampTexture";

    [Header("本地保存")]
    [Tooltip("相对 Assets 的路径，例如 AA_XX/AbsorptionScatter_Ramp.png")]
    public string SaveAssetPath = "AA_XX/AbsorptionScatter_Ramp.png";

    private Texture2D generatedRampTexture;
    private Renderer targetRenderer;
    private MaterialPropertyBlock propertyBlock;
    private int texturePropertyId;

    void OnEnable()
    {
        texturePropertyId = Shader.PropertyToID(RampTextureProperty);
        targetRenderer = GetComponent<Renderer>();
        if (targetRenderer == null)
        {
            Debug.LogError("[WaterRampSimple] 必须挂载在有 Renderer 的物体上。", this);
            return;
        }

        ApplyRamp();
    }

    void OnValidate()
    {
        if (isActiveAndEnabled)
            ApplyRamp();
    }

    void OnDisable()
    {
        if (generatedRampTexture != null)
        {
            if (Application.isPlaying)
                Destroy(generatedRampTexture);
            else
                DestroyImmediate(generatedRampTexture);

            generatedRampTexture = null;
        }
    }

    /// <summary>从 Gradient 生成 2 行 Ramp 并写入 MaterialPropertyBlock</summary>
    public void ApplyRamp()
    {
        if (targetRenderer == null)
            targetRenderer = GetComponent<Renderer>();
        if (targetRenderer == null)
            return;

        EnsureRampTexture();
        FillRampPixels();
        generatedRampTexture.Apply(false, false);

        if (propertyBlock == null)
            propertyBlock = new MaterialPropertyBlock();

        targetRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetTexture(texturePropertyId, generatedRampTexture);
        targetRenderer.SetPropertyBlock(propertyBlock);
    }

    /// <summary>保存 Ramp 到本地（Editor 写 Assets，Runtime 写 persistentDataPath）</summary>
    public bool SaveRampToLocal(string relativePath = null)
    {
        EnsureRampTexture();
        FillRampPixels();
        generatedRampTexture.Apply(false, false);

#if UNITY_EDITOR
        string assetRelativePath = string.IsNullOrEmpty(relativePath) ? SaveAssetPath : relativePath;
        string fullPath = Path.Combine(Application.dataPath, assetRelativePath).Replace('\\', '/');
        string dir = Path.GetDirectoryName(fullPath);
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllBytes(fullPath, generatedRampTexture.EncodeToPNG());
        AssetDatabase.Refresh();

        var importer = AssetImporter.GetAtPath("Assets/" + assetRelativePath) as TextureImporter;
        if (importer != null)
        {
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        Debug.Log($"[WaterRampSimple] Ramp 已保存到 Assets/{assetRelativePath}", this);
        return true;
#else
        string fileName = string.IsNullOrEmpty(relativePath)
            ? "AbsorptionScatter_Ramp.png"
            : Path.GetFileName(relativePath);

        string runtimePath = Path.Combine(Application.persistentDataPath, fileName);
        File.WriteAllBytes(runtimePath, generatedRampTexture.EncodeToPNG());
        Debug.Log($"[WaterRampSimple] Ramp 已保存到 {runtimePath}", this);
        return true;
#endif
    }

    private void EnsureRampTexture()
    {
        if (generatedRampTexture != null
            && generatedRampTexture.width == RampWidth
            && generatedRampTexture.height == 2)
            return;

        if (generatedRampTexture != null)
        {
            if (Application.isPlaying)
                Destroy(generatedRampTexture);
            else
                DestroyImmediate(generatedRampTexture);
        }

        generatedRampTexture = new Texture2D(RampWidth, 2, TextureFormat.RGBA32, false)
        {
            name = "AbsorptionScatter_Ramp",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
    }

    private void FillRampPixels()
    {
        for (int x = 0; x < RampWidth; x++)
        {
            float t = RampWidth > 1 ? x / (RampWidth - 1f) : 0f;
            generatedRampTexture.SetPixel(x, 0, AbsorptionRamp.Evaluate(t));
            generatedRampTexture.SetPixel(x, 1, ScatterRamp.Evaluate(t));
        }
    }
}