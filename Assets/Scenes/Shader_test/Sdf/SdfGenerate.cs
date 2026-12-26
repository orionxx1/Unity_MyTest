using UnityEngine;

public class SdfGenerate : MonoBehaviour
{
    [Header("生成 SDF 基础参数")]
    [Tooltip("需要处理的源贴图文件夹路径，例如: Assets/Textures")]
    public string inputPath = "Assets/Textures";

    [Tooltip("SDF 输出的文件夹路径 (也是 Blend 的输入路径)，例如: Assets/SDF_Output")]
    public string savePath = "Assets/SDF_Output";
    public string fileSuffix = "_sdf";

    public Shader shader;
    public int spread = 16;
    public Vector2 size = new Vector2(1024, 1024);

    [Header("合并 SDF (Blend) 参数")]
    [Tooltip("用于混合 8 张 SDF 的 Shader (sdf/blend)")]
    public Shader blendShader;

    [Tooltip("合并结果输出的文件夹")]
    public string blendSavePath = "Assets/Blend_Output";

    [Tooltip("合并结果的文件名")]
    public string blendFileName = "sdf_blended";

    [Range(0f, 0.05f)] public float blendDelta = 0.01f;

    [HideInInspector] public RenderTexture rt;
}
