using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class BurshFilter : ScriptableRendererFeature
{
    public Material m_Material;
    public RenderPassEvent m_RenderPassEvent = RenderPassEvent.AfterRenderingTransparents;

    BurshFilterPass m_Pass;

    public override void Create()
    {
        m_Pass = new BurshFilterPass
        {
            renderPassEvent = m_RenderPassEvent
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        CameraType cameraType = renderingData.cameraData.cameraType;
        if (cameraType == CameraType.Preview || cameraType == CameraType.Reflection)
            return;

        if (m_Material == null)
            return;

        if (!ShouldRender(renderingData))
            return;

        bool debug = BurshFilterPass.IsDebugView(m_Material);
        if (!debug)
        {
            var volume = VolumeManager.instance.stack.GetComponent<BurshFilterVolume>();
            if (volume == null || !volume.IsActive())
                return;
        }

        m_Pass.Setup(m_Material);
        renderer.EnqueuePass(m_Pass);
    }

    bool ShouldRender(in RenderingData renderingData)
    {
        CameraType cameraType = renderingData.cameraData.cameraType;
        if (cameraType == CameraType.Preview || cameraType == CameraType.Reflection)
            return false;

        if (m_Material == null)
            return false;

        bool debug = BurshFilterPass.IsDebugView(m_Material);

        if (!Application.isPlaying && !debug)
            return false;

        if (cameraType == CameraType.SceneView && !debug)
            return false;

        if (renderingData.cameraData.renderType == CameraRenderType.Overlay)
            return false;

        return true;
    }

    protected override void Dispose(bool disposing)
    {
        m_Pass?.Dispose();
        m_Pass = null;
    }
}

public class BurshFilterPass : ScriptableRenderPass
{
    const string kProfilerTag = "BurshFilter_Pass";
    static readonly ProfilingSampler s_ProfilingSampler = new ProfilingSampler(kProfilerTag);
    static readonly int FadeAmountId = Shader.PropertyToID("_FadeAmount");

    static readonly int BrushDebugId = Shader.PropertyToID("_BRUSH_DEBUG");

    Material m_Material;
    RTHandle m_TempRT;
    BurshFilterVolume m_Volume;

    bool m_WantBlack;
    float m_Fade;
    int m_LastInputFrame = -1;

    public BurshFilterPass()
    {
        profilingSampler = s_ProfilingSampler;
    }

    public void Setup(Material material)
    {
        m_Material = material;
    }

    public static bool IsDebugView(Material material)
    {
        if (material == null)
            return false;

        try
        {
            if (!material.HasProperty(BrushDebugId))
                return false;
            return material.GetFloat(BrushDebugId) > 0.5f;
        }
        catch (MissingReferenceException)
        {
            return false;
        }
    }

    public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
    {
        m_Volume = VolumeManager.instance.stack.GetComponent<BurshFilterVolume>();
        ConfigureInput(ScriptableRenderPassInput.Color);

        var desc = renderingData.cameraData.cameraTargetDescriptor;
        desc.depthBufferBits = 0;
        desc.msaaSamples = 1;
        RenderingUtils.ReAllocateIfNeeded(ref m_TempRT, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_BurshFilter_TempRT");
    }

    public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
    {
        if (m_Material == null)
            return;

        bool debug = IsDebugView(m_Material);
        if (!debug)
        {
            if (m_Volume == null || !m_Volume.IsActive())
                return;

            PollToggle();
            UpdateFade();
            if (m_Fade <= 0.0001f)
                return;
        }

        RTHandle cameraColor = renderingData.cameraData.renderer.cameraColorTargetHandle;
        if (cameraColor == null || m_TempRT == null)
            return;

        CommandBuffer cmd = CommandBufferPool.Get(kProfilerTag);
        using (new ProfilingScope(cmd, s_ProfilingSampler))
        {
            float visualFade = 1f;
            if (!debug)
            {
                visualFade = m_Fade;
                if (m_Volume != null && m_Volume.useSmoothStep.value)
                    visualFade = m_Fade * m_Fade * (3f - 2f * m_Fade);
            }

            m_Material.SetFloat(FadeAmountId, visualFade);
            Blitter.BlitCameraTexture(cmd, cameraColor, m_TempRT, m_Material, 0);
            Blitter.BlitCameraTexture(cmd, m_TempRT, cameraColor);
        }

        context.ExecuteCommandBuffer(cmd);
        CommandBufferPool.Release(cmd);
    }

    void PollToggle()
    {
        BurshFilterInputHook.EnsureExists();

        if (Time.frameCount == m_LastInputFrame)
            return;

        m_LastInputFrame = Time.frameCount;

        if (BurshFilterInputHook.ConsumeToggle())
        {
            m_WantBlack = !m_WantBlack;
            Debug.Log($"[BurshFilter] 按键触发，切换为 {(m_WantBlack ? "变黑" : "复原")}，当前Fade={m_Fade:0.00}");
        }
    }

    void UpdateFade()
    {
        if (m_Volume == null)
            return;

        float target = m_WantBlack ? 1f : 0f;
        float duration = m_WantBlack
            ? Mathf.Max(m_Volume.fadeToBlackDuration.value, 0f)
            : Mathf.Max(m_Volume.fadeBackDuration.value, 0f);

        if (duration <= 0f)
        {
            m_Fade = target;
            return;
        }

        m_Fade = Mathf.MoveTowards(m_Fade, target, Time.deltaTime / duration);
    }

    public override void OnCameraCleanup(CommandBuffer cmd)
    {
    }

    public void Dispose()
    {
        m_TempRT?.Release();
        m_TempRT = null;
    }
}

/// <summary>
/// GetKeyDown 必须在 Update 里读。渲染 Pass.Execute 发生在输入采样之后，直接读经常是 false。
/// </summary>
class BurshFilterInputHook : MonoBehaviour
{
    static BurshFilterInputHook s_Instance;
    static bool s_ToggleQueued;

    public static void EnsureExists()
    {
        if (s_Instance != null)
            return;

        var go = new GameObject("[BurshFilterInputHook]");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        s_Instance = go.AddComponent<BurshFilterInputHook>();
        Debug.Log("[BurshFilter] 输入监听已启动（默认键看 Volume 的触发按键）");
    }

    public static bool ConsumeToggle()
    {
        if (!s_ToggleQueued)
            return false;

        s_ToggleQueued = false;
        return true;
    }

    void Update()
    {
        var stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
        var volume = stack != null ? stack.GetComponent<BurshFilterVolume>() : null;
        if (volume == null || !volume.IsActive())
            return;

        KeyCode key = volume.toggleKey.value;
        if (key != KeyCode.None && Input.GetKeyDown(key))
            s_ToggleQueued = true;
    }
}
