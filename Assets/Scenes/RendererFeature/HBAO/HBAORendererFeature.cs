using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DisallowMultipleRendererFeature("HBAO")]
[Tooltip("Horizon-Based Ambient Occlusion，由 Volume AmbientOcclusion 控制")]
public class HBAORendererFeature : ScriptableRendererFeature
{
    [SerializeField] Shader m_HBAOShader;
    [SerializeField] RenderPassEvent PassEvent = RenderPassEvent.AfterRenderingTransparents;

    HBAOComputePass m_Pass;
    Material m_Material;

    public override void Create()
    {
        if (m_HBAOShader == null)
            m_HBAOShader = Shader.Find("Hidden/Universal Render Pipeline/HBAO");

        m_Pass ??= new HBAOComputePass();
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (!TryGetMaterial())
            return;

        var ao = VolumeManager.instance.stack.GetComponent<AmbientOcclusion>();
        if (ao == null || !ao.IsActive())
            return;

        if (renderingData.cameraData.cameraType == CameraType.Preview)
            return;

        if (m_Pass.Setup(m_Material, ao, PassEvent))
            renderer.EnqueuePass(m_Pass);
    }

    protected override void Dispose(bool disposing)
    {
        m_Pass?.Dispose();
        m_Pass = null;
        CoreUtils.Destroy(m_Material);
        m_Material = null;
    }

    bool TryGetMaterial()
    {
        if (m_HBAOShader == null || !m_HBAOShader.isSupported)
            return false;

        // 热重载 / 编译中会落到 Internal-Loading，此时不要创建或继续使用材质
        if (!HBAOComputePass.IsShaderUsable(m_HBAOShader))
            return false;

        if (m_Material == null)
        {
            m_Material = CoreUtils.CreateEngineMaterial(m_HBAOShader);
            if (m_Material != null)
            {
                m_Material.DisableKeyword(HBAOShaderKeywords.AOMask);
                m_Material.DisableKeyword(HBAOShaderKeywords.UsePreviousAO);
            }
        }
        else if (m_Material.shader != m_HBAOShader)
        {
            // shader 资源已换或被替换成 Loading/Error 时重建
            CoreUtils.Destroy(m_Material);
            m_Material = CoreUtils.CreateEngineMaterial(m_HBAOShader);
        }

        return HBAOComputePass.IsMaterialReady(m_Material, HBAOComputePass.kRequiredPassCount);
    }
}

internal class HBAOComputePass : ScriptableRenderPass
{
    const int kAlignSize = 4;
    const string kProfilerTag = "HBAO";

    /// <summary>Pass0 HBAO … Pass5 Composite，Split 路径最高用到 index 5。</summary>
    public const int kRequiredPassCount = 6;

    static readonly ProfilingSampler s_ProfilingSampler = new ProfilingSampler(kProfilerTag);

    static readonly Vector2[] s_AoSplitList =
    {
        new Vector2(0, 0), new Vector2(2, 0), new Vector2(0, 2), new Vector2(2, 2),
        new Vector2(1, 1), new Vector2(3, 1), new Vector2(1, 3), new Vector2(3, 3),
        new Vector2(0, 1), new Vector2(2, 1), new Vector2(0, 3), new Vector2(2, 3),
        new Vector2(1, 0), new Vector2(3, 0), new Vector2(1, 2), new Vector2(3, 2),
    };

    Material m_Material;
    AmbientOcclusion m_Settings;

    Texture2D m_NoiseTex;
    Texture2D m_DefaultAoTex; // 关闭 UsePreviousAO 时，作为 _PreviousAoRT 占位（表示无历史 = 不遮蔽）

    readonly RTHandle[] m_AoHistory = new RTHandle[2];  // 两个 AO RT，每帧交替计算，互作为历史帧
    int m_HistoryIndex = 0;
    Matrix4x4 m_PreviousViewProjection;                 // 本帧 VP 矩阵，供下一帧重投影
    bool m_HasPreviousViewProjection;                   // m_PreviousViewProjection 已计算标识符

    RenderTextureDescriptor m_CameraDescriptor;
    RenderTextureDescriptor m_AoDescriptor;
    RTHandle m_CompositeTempColor;

    public HBAOComputePass()
    {
        profilingSampler = s_ProfilingSampler;
    }

    public bool Setup(Material material, AmbientOcclusion settings, RenderPassEvent PassEvent)
    {
        m_Material = material;
        m_Settings = settings;
        renderPassEvent = PassEvent;

        // 不透明渲染完成后zhixng执行
        ConfigureInput(ScriptableRenderPassInput.Normal);
        return IsMaterialReady(m_Material, kRequiredPassCount);
    }

    public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
    {
        m_CameraDescriptor = renderingData.cameraData.cameraTargetDescriptor;
        m_CameraDescriptor.msaaSamples = 1;

        var compositeDesc = m_CameraDescriptor;
        compositeDesc.depthBufferBits = 0;
        RenderingUtils.ReAllocateIfNeeded(ref m_CompositeTempColor, compositeDesc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_HBAOCompositeTemp");
    }

    public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
    {
        if (m_Settings == null || !m_Settings.IsActive())
            return;
        if (!IsMaterialReady(m_Material, kRequiredPassCount))
            return;

        CommandBuffer cmd = CommandBufferPool.Get(kProfilerTag);
        using (new ProfilingScope(cmd, s_ProfilingSampler))
        {
            SetupKeywords(cmd);
            ExecuteHBAO(cmd, ref renderingData);
            ExecuteComposite(cmd, ref renderingData);
            ClearKeywords(cmd);
        }
        context.ExecuteCommandBuffer(cmd);
        CommandBufferPool.Release(cmd);
    }

    public static bool IsShaderUsable(Shader shader)
    {
        if (shader == null || !shader.isSupported)
            return false;

        string name = shader.name;
        if (string.IsNullOrEmpty(name))
            return false;

        return true;
    }

    public static bool IsMaterialReady(Material material, int minPassCount)
    {
        if (material == null)
            return false;
        //if (!IsShaderUsable(material.shader))
        //    return false;
        if (material.passCount < minPassCount)
            return false;
        return true;
    }
    
    bool CanDrawPass(int passIndex)
    {
        return m_Material != null && passIndex >= 0 && passIndex < m_Material.passCount;
    }

    public void Dispose()
    {
        m_AoHistory[0]?.Release();
        m_AoHistory[1]?.Release();
        m_AoHistory[0] = null;
        m_AoHistory[1] = null;

        m_CompositeTempColor?.Release();
        m_CompositeTempColor = null;

        if (m_NoiseTex != null)
        {
            CoreUtils.Destroy(m_NoiseTex);
            m_NoiseTex = null;
        }

        if (m_DefaultAoTex != null)
        {
            CoreUtils.Destroy(m_DefaultAoTex);
            m_DefaultAoTex = null;
        }
    }

    // AO 计算逻辑执行
    void ExecuteHBAO(CommandBuffer cmd, ref RenderingData renderingData)
    {
        ref var cameraData = ref renderingData.cameraData;
        var camera = cameraData.camera;

        EnsureNoiseTexture();       // 这个 Noise Texture shader 中并没有用到，用的是 IGN，可以考虑删除
        EnsureDefaultAoTexture();

        int fullWidth = m_CameraDescriptor.width;
        int fullHeight = m_CameraDescriptor.height;

        m_Material.SetVector(HBAOShaderKeywords.TexelSize,
            new Vector4(1f / fullWidth, 1f / fullHeight, fullWidth, fullHeight));
        m_Material.SetVector(HBAOShaderKeywords.Param, new Vector4(
            m_Settings.Intensity.value,
            m_Settings.Radius.value,
            m_Settings.Atten.value,
            m_Settings.Bias.value));
        m_Material.SetTexture(HBAOShaderKeywords.AONoiseTex, m_NoiseTex);

        float aoTextureSize = Mathf.Max(1f, m_Settings.AOTextureSize.value);
        float aoParamsW = m_Settings.UseSplitAO.value ? m_Settings.BlurRadius.value : 0f;
        cmd.SetGlobalVector(HBAOShaderKeywords.AOParams, new Vector4(
            aoTextureSize,
            m_Settings.AoDistance.value,
            Mathf.Approximately(aoTextureSize, 2f) ? 0.5f : 1f,
            aoParamsW));

        SetupTemporalGlobals(cmd, camera);

        m_AoDescriptor = m_CameraDescriptor;
        m_AoDescriptor.width = Mathf.Max(1, (int)(fullWidth / aoTextureSize));
        m_AoDescriptor.height = Mathf.Max(1, (int)(fullHeight / aoTextureSize));
        // 向下对齐到 4 的倍数（kAlignSize = 4，Split AO 分块需要）
        m_AoDescriptor.width = (m_AoDescriptor.width / kAlignSize) * kAlignSize;        
        m_AoDescriptor.height = (m_AoDescriptor.height / kAlignSize) * kAlignSize;
        m_AoDescriptor.depthBufferBits = 0;
        m_AoDescriptor.msaaSamples = 1;
        m_AoDescriptor.useMipMap = false;
        m_AoDescriptor.autoGenerateMips = false;
        m_AoDescriptor.colorFormat = RenderTextureFormat.R8;

        int writeIndex = m_HistoryIndex;
        RenderingUtils.ReAllocateIfNeeded(ref m_AoHistory[writeIndex], m_AoDescriptor,
            FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_CustomHBAO_History");

        SetPreviousAoTexture(cmd);

        if (m_Settings.UseSplitAO.value)
        { 
            ExecuteSplitAO(cmd);
        }
        else if (CanDrawPass(0))
        {
            // 手动传入世界空间到观察空间矩阵
            m_Material.SetMatrix(HBAOShaderKeywords.MatrixV, camera.worldToCameraMatrix);
            cmd.Blit(null, BlitDstDiscardContent(cmd, m_AoHistory[writeIndex].nameID), m_Material, 0);
        }

        cmd.SetGlobalTexture(HBAOShaderKeywords.CustomHBAOTex, m_AoHistory[writeIndex]);

        m_HistoryIndex = 1 - m_HistoryIndex;
        StoreViewProjection(camera);    
    }

    // AO 合成到相机中
    void ExecuteComposite(CommandBuffer cmd, ref RenderingData renderingData)
    {
        if (m_CompositeTempColor == null || !CanDrawPass(5))
            return;

        var source = renderingData.cameraData.renderer.cameraColorTargetHandle;

        Blitter.BlitCameraTexture(cmd, source, m_CompositeTempColor, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store, m_Material, 5);
        Blitter.BlitCameraTexture(cmd, m_CompositeTempColor, source);
    }

    void SetupKeywords(CommandBuffer cmd)
    {
        // global keyword：整段 HBAO 绘制期间开启，结束时 Clear，避免泄漏到后续渲染
        if (m_Settings.AOStencilCheck.value)
            Debug.LogWarning("[HBAO] AOStencilCheck 需要 _GlabalMaskTexture，当前已忽略。");

        // Mask 暂未接入
        CoreUtils.SetKeyword(cmd, HBAOShaderKeywords.AOMask, false);
        CoreUtils.SetKeyword(cmd, HBAOShaderKeywords.UsePreviousAO, m_Settings.UsePreviousAO.value);
    }

    void ClearKeywords(CommandBuffer cmd)
    {
        CoreUtils.SetKeyword(cmd, HBAOShaderKeywords.AOMask, false);
        CoreUtils.SetKeyword(cmd, HBAOShaderKeywords.UsePreviousAO, false);
    }

    // 传入历史帧相关参数
    void SetupTemporalGlobals(CommandBuffer cmd, Camera camera)
    {
        if (m_HasPreviousViewProjection)
            cmd.SetGlobalMatrix(HBAOShaderKeywords.PreVP, m_PreviousViewProjection);
        else
            cmd.SetGlobalMatrix(HBAOShaderKeywords.PreVP, camera.projectionMatrix * camera.worldToCameraMatrix);

        cmd.SetGlobalMatrix(HBAOShaderKeywords.InvV, camera.cameraToWorldMatrix);
    }

    // 传入历史帧 RT 
    void SetPreviousAoTexture(CommandBuffer cmd)
    {
        if (!m_Settings.UsePreviousAO.value)
        {
            cmd.SetGlobalTexture(HBAOShaderKeywords.PreviousAoRT, m_DefaultAoTex);
            return;
        }

        int readIndex = 1 - m_HistoryIndex;
        if (m_AoHistory[readIndex] != null)
            cmd.SetGlobalTexture(HBAOShaderKeywords.PreviousAoRT, m_AoHistory[readIndex]);
        else
            cmd.SetGlobalTexture(HBAOShaderKeywords.PreviousAoRT, m_DefaultAoTex);
    }

    // AO 分帧计算
    void ExecuteSplitAO(CommandBuffer cmd)
    {
        int writeIndex = m_HistoryIndex;
        var splitDesc = m_AoDescriptor;
        splitDesc.width = Mathf.Max(1, splitDesc.width / 2);
        splitDesc.height = Mathf.Max(1, splitDesc.height / 2);

        cmd.GetTemporaryRT(HBAOShaderKeywords.SplitAoRT, splitDesc);        // R8 AO 分块缓存

        var depthDesc = splitDesc;
        depthDesc.colorFormat = RenderTextureFormat.Depth;
        depthDesc.depthBufferBits = 32;
        cmd.GetTemporaryRT(HBAOShaderKeywords.SplitAoDepthRT, depthDesc);   // Depth 下采样 

        // 再 /2 的低分辨率 Clamp RT，同时也是单个象限的分辨率
        splitDesc.width = Mathf.Max(1, splitDesc.width / 2);
        splitDesc.height = Mathf.Max(1, splitDesc.height / 2);
        cmd.GetTemporaryRT(HBAOShaderKeywords.LowResolutionAoRT, splitDesc);     

        int frameCountMod4 = Time.frameCount % 4;
        // downSample 前先初始化，计算第一个相位
        var scaleOffsetNoise = new Vector4(
            kAlignSize,
            s_AoSplitList[frameCountMod4 * 4].x / (float)kAlignSize,
            s_AoSplitList[frameCountMod4 * 4].y / (float)kAlignSize, 
            0f);
        cmd.SetGlobalVector(HBAOShaderKeywords.CurrentFrameScaleOffsetNoise, scaleOffsetNoise);
        cmd.SetGlobalVector(HBAOShaderKeywords.AoTexelSize, new Vector4(
            1f / splitDesc.width, 1f / splitDesc.height, splitDesc.width, splitDesc.height));

        // DownSample Pass
        cmd.Blit(null, BlitDstDepthDiscardContent(cmd, HBAOShaderKeywords.SplitAoDepthRT), m_Material, 1);
        cmd.SetGlobalTexture(HBAOShaderKeywords.LRDTexture, HBAOShaderKeywords.SplitAoDepthRT);

        // SplitAo 一次全屏：C# 算统一 rnd，片元按象限偏移。
        // .x = halfSize（AoCombine 用），.w = frame%4
        float halfSize = kAlignSize / 2f;
        Vector2 firstSplit = s_AoSplitList[frameCountMod4 * 4];
        scaleOffsetNoise.w = InterleavedGradientNoise(
            new Vector2(firstSplit.x, kAlignSize - firstSplit.y - 1), Time.frameCount >> 2);
        cmd.SetGlobalVector(HBAOShaderKeywords.CurrentFrameScaleOffsetNoise, scaleOffsetNoise);
        cmd.SetGlobalVector(HBAOShaderKeywords.CurrentFramePhsyicalScaleOffsetNoise, new Vector4(
            halfSize,
            0f,
            0f,
            frameCountMod4));

        BlitDstDiscardContent(cmd, HBAOShaderKeywords.SplitAoRT);
        cmd.DrawMesh(RenderingUtils.fullscreenMesh, Matrix4x4.identity, m_Material, 0, 2);

        // AoCombine 用本帧最后一个相位推出 4 个 fit 位置（原先循环最后一次写入）
        Vector2 lastSplit = s_AoSplitList[frameCountMod4 * 4 + 3];
        cmd.SetGlobalVector(HBAOShaderKeywords.CurrentFrameScaleOffsetNoise, new Vector4(
            kAlignSize, lastSplit.x / kAlignSize, lastSplit.y / kAlignSize, 0f));

        // AoClampCredential Pass
        // 对 SplitAoRT 四个象限做平均，得到低分辨率「可信 AO」，用于约束历史帧、减少拖影
        cmd.Blit(null, BlitDstDiscardContent(cmd, HBAOShaderKeywords.LowResolutionAoRT), m_Material, 3);
        cmd.SetGlobalTexture(HBAOShaderKeywords.ClampRT, HBAOShaderKeywords.LowResolutionAoRT);

        // AoCombine Pass
        // 把分块结果 + 历史帧 + Clamp 合并，写入 m_AoHistory[writeIndex]（最终 AO RT）
        cmd.Blit(null, BlitDstDiscardContent(cmd, m_AoHistory[writeIndex].nameID), m_Material, 4);

        cmd.ReleaseTemporaryRT(HBAOShaderKeywords.SplitAoRT);
        cmd.ReleaseTemporaryRT(HBAOShaderKeywords.SplitAoDepthRT);
        cmd.ReleaseTemporaryRT(HBAOShaderKeywords.LowResolutionAoRT);
    }

    // 保存本帧 VP 矩阵，供下一帧重投影 
    void StoreViewProjection(Camera camera)
    {
        // 得到与 GPU 一致的投影矩阵
        m_PreviousViewProjection = GL.GetGPUProjectionMatrix(camera.projectionMatrix, false) * camera.worldToCameraMatrix;
        m_HasPreviousViewProjection = true;
    }

    static BuiltinRenderTextureType BlitDstDiscardContent(CommandBuffer cmd, RenderTargetIdentifier rt)
    {
        // DontCare 表示不需要读取 RT 原有内容，Tile-Based GPU 上可节省带宽
        cmd.SetRenderTarget(new RenderTargetIdentifier(rt, 0, CubemapFace.Unknown, -1),
            RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store,
            RenderBufferLoadAction.DontCare, RenderBufferStoreAction.DontCare);
        return BuiltinRenderTextureType.CurrentActive;
    }

    static BuiltinRenderTextureType BlitDstDepthDiscardContent(CommandBuffer cmd, RenderTargetIdentifier rt)
    {
        cmd.SetRenderTarget(new RenderTargetIdentifier(rt, 0, CubemapFace.Unknown, -1),
            RenderBufferLoadAction.DontCare, RenderBufferStoreAction.DontCare,
            RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
        return BuiltinRenderTextureType.CurrentActive;
    }

    static float Frac(float f) => f - Mathf.Floor(f);

    // Jimenez 的 IGN 噪声，空间上分布均匀、时间上随帧变化。Split 路径里给每个分块不同的随机旋转角，打破固定采样 pattern 的带状瑕疵
    static float InterleavedGradientNoise(Vector2 pixCoord, int frameCount)
    {
        var magic = new Vector3(0.06711056f, 0.00583715f, 52.9829189f);
        var frameMagicScale = new Vector2(2.083f, 4.867f);
        pixCoord += frameCount * frameMagicScale;
        return Frac(magic.z * Frac(Vector2.Dot(pixCoord, new Vector2(magic.x, magic.y))));
    }

    /// <summary>
    /// 加载 1×1 白色纹理，表示「无 AO / 无历史」（值为 1 = 不遮蔽）
    /// </summary>
    void EnsureDefaultAoTexture()
    {
        if (m_DefaultAoTex != null)
            return;

        m_DefaultAoTex = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
        m_DefaultAoTex.SetPixel(0, 0, new Color(1f, 1f, 1f, 1f));
        m_DefaultAoTex.Apply();
    }

    /// <summary>
    /// 懒加载 32×32 噪声纹理
    /// </summary>
    void EnsureNoiseTexture()
    {
        if (m_NoiseTex != null)
            return;

        const int textureSize = 32;
        const int coreSize = 4;
        m_NoiseTex = new Texture2D(textureSize, textureSize,
            SystemInfo.SupportsTextureFormat(TextureFormat.RHalf) ? TextureFormat.RHalf : TextureFormat.RGBAHalf,
            false, true);
        m_NoiseTex.filterMode = FilterMode.Point;
        m_NoiseTex.wrapMode = TextureWrapMode.Repeat;

        int total = coreSize * coreSize;            // 16
        var pixels = new float[total];
        int wrapCount = textureSize / coreSize;     // 8
        int wrapTotal = wrapCount * wrapCount;      // 8 * 8

        for (int n = 0; n < wrapTotal; n++)
        {
            int offsetX = (n % wrapCount) * coreSize;
            int offsetY = (n / wrapCount) * coreSize;
            float z = 0f;
            for (int x = 0; x < coreSize; x++)
            {
                for (int y = 0; y < coreSize; y++)
                {
                    float temp = z++ / total;
                    pixels[y * coreSize + x] = temp + UnityEngine.Random.value / total;
                }
            }

            int count = total;
            while (count > 0)
            {
                count--;
                int index = (int)(UnityEngine.Random.value * count);
                float value = pixels[index];
                pixels[index] = pixels[count];
                m_NoiseTex.SetPixel(count % coreSize + offsetX, count / coreSize + offsetY, new Color(value, 0f, 0f));
            }
        }

        m_NoiseTex.Apply();
    }

}

public static class HBAOShaderKeywords
{
    public const string UsePreviousAO = "_HBAO_USE_PREVIOUS_AO";
    public const string AOMask = "_AO_MASK";

    //public static readonly int DepthTexture = Shader.PropertyToID("_DepthTexture");
    public static readonly int AONoiseTex = Shader.PropertyToID("_AO_NoiseTex");
    public static readonly int PreviousAoRT = Shader.PropertyToID("_PreviousAoRT");     // 历史 AO 双缓冲

    public static readonly int LRDTexture = Shader.PropertyToID("_LRDTexture");
    public static readonly int SplitAoRT = Shader.PropertyToID("_SplitAoRT");
    public static readonly int ClampRT = Shader.PropertyToID("_ClampRT");
    public static readonly int SplitAoDepthRT = Shader.PropertyToID("_SplitAoDepthRT");
    public static readonly int LowResolutionAoRT = Shader.PropertyToID("_LowResolutionAoRTID");
    public static readonly int CustomHBAOTex = Shader.PropertyToID("_CustomHBAOTex");

    public static readonly int MatrixV = Shader.PropertyToID("_Matrix_V");      // 相机 worldToCamera
    public static readonly int TexelSize = Shader.PropertyToID("_TexelSize");   // 全屏分辨率

    public static readonly int Param = Shader.PropertyToID("_Param");           
    // Intensity / Radius / Atten 距离衰减 / Bias 角度偏移，减少自遮挡
    public static readonly int AOParams = Shader.PropertyToID("_AO_Params");
    // AOTextureSize 下采样倍数（1/2/3） / AoDistance 远距离衰减参考 / 缩放系数 / BlurRadius Split 路径历史帧 Clamp 强度

    // 时域相关 Volume
    public static readonly int PreVP = Shader.PropertyToID("_PreVP");           // 当前帧 worldToCamera 矩阵
    public static readonly int InvV = Shader.PropertyToID("_InvV");             // 当前帧 cameraToWorld 矩阵

    public static readonly int CurrentFrameScaleOffsetNoise = Shader.PropertyToID("_CurrentFrameScaleOffsetNoise");
    public static readonly int CurrentFramePhsyicalScaleOffsetNoise = Shader.PropertyToID("_CurrentFramePhsyicalScaleOffsetNoise");
    public static readonly int AoTexelSize = Shader.PropertyToID("_AoTexelSize");       // 1/AORTpixel_x; 1/AORTpixel_y; AORTpixel_x; AORTpixel_y
}