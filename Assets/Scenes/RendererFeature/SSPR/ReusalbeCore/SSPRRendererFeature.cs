// see README here: https://github.com/ColinLeung-NiloCat/UnityURP-MobileScreenSpacePlanarReflection

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static SSPRRendererFeature;
using static UnityEngine.AudioSettings;

public class SSPRRendererFeature : ScriptableRendererFeature
{
    public static SSPRRendererFeature instance; 

    [System.Serializable]
    public class PassSettings
    {
        [Header("Settings")]
        public bool ShouldRenderSSPR = true;
        public ComputeShader cs = null;
        public float HorizontalReflectionPlaneHeightWS = 0.01f; // 默认比地面高一点，以避免用户在 y = 0 处放置地平面时发生 ZFighting
        [Range(0.01f, 1f)]
        public float FadeOutScreenBorderWidthVerticle = 0.25f;      // 淡出屏幕边框垂直宽度
        [Range(0.01f, 1f)]
        public float FadeOutScreenBorderWidthHorizontal = 0.35f;    // 淡出屏幕边框水平宽度
        [Range(0,8f)]
        public float ScreenLRStretchIntensity = 4;      // 屏幕下方左右拉伸强度
        [Range(-1f,1f)]
        public float ScreenLRStretchThreshold = 0.7f;   // 屏幕下方左右拉伸阈值
        [ColorUsage(true,true)]
        public Color TintColor = Color.white;

        [Header("性能设置")]
        [Range(128, 1024)]
        public int RT_height = 512;
        public bool UseHDR = true;
        [Tooltip("填充孔修复")]
        public bool ApplyFillHoleFix = true;

        [Header("默认是否为高质量")]
        public bool DefaultIsNonMobilePath = false;

        [Header("平台兼容性测试")]
        public bool EnablePerPlatformAutoSafeGuard = true;
    }
    public PassSettings Settings = new PassSettings();

    SSPRRenderPass m_ScriptablePass;

    public override void Create()
    {
        instance = this;

        if (Settings == null || Settings.cs == null)
        {
            Debug.LogError("SSPRRendererFeature: Settings or CS is null.");
            return;
        }

        m_ScriptablePass = new SSPRRenderPass(Settings);

        m_ScriptablePass.renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
    if (m_ScriptablePass == null)
        return;
    if (!IsSSPRSupported())
        return;

        renderer.EnqueuePass(m_ScriptablePass);
    }

    // cs 检测
    public bool IsSSPRSupported()
    {
        return Settings != null
            && Settings.cs != null
            && SystemInfo.supportsComputeShaders;
    }
}


public class SSPRRenderPass : ScriptableRenderPass
{
    static readonly int _SSPR_ColorRT_pid = Shader.PropertyToID("_SSPR_ColorRT");
    static readonly int _SSPR_PackedDataRT_pid = Shader.PropertyToID("_SSPR_PackedDataRT");
    static readonly int _SSPR_PosWSyRT_pid = Shader.PropertyToID("_SSPR_PosWSyRT");
    RenderTargetIdentifier _SSPR_ColorRT_rti = new RenderTargetIdentifier(_SSPR_ColorRT_pid);
    RenderTargetIdentifier _SSPR_PackedDataRT_rti = new RenderTargetIdentifier(_SSPR_PackedDataRT_pid);
    RenderTargetIdentifier _SSPR_PosWSyRT_rti = new RenderTargetIdentifier(_SSPR_PosWSyRT_pid);

    ShaderTagId lightMode_SSPR_sti = new ShaderTagId("SSPR");

    const int SHADER_NUMTHREAD_X = 8;
    const int SHADER_NUMTHREAD_Y = 8;

    bool useMobliePath = true;

    PassSettings settings;
    ComputeShader cs;

    private int RTHeight;
    private int RTWidth;

    public SSPRRenderPass(PassSettings settings)
    {
        if (settings == null || settings.cs == null)
        {
            Debug.LogError("SSPRRendererFeature: Settings or CS is null.");
            return;
        }

        this.settings = settings;
        cs = settings.cs;
    }


    public override void Configure(CommandBuffer cmd, RenderTextureDescriptor cameraTextureDescriptor)
    {
        RTHeight = GetRTHeight(settings.RT_height);
        RTWidth = GetRTWidth(RTHeight);
        RenderTextureDescriptor rtd = new RenderTextureDescriptor(RTWidth, RTHeight, RenderTextureFormat.Default, 0, 0);

        rtd.sRGB = false;               // 关闭伽马校正，因为这些数据已经是线性的
        rtd.enableRandomWrite = true;   // computeShader 中使用 RWTexture2D 需开启

        // color RT
        bool shouldUseHDRColorRT = settings.UseHDR;
        if (cameraTextureDescriptor.colorFormat == RenderTextureFormat.ARGB32)
            shouldUseHDRColorRT = false;    // 如果没有 HDR 的信息来反映，就不需要 HDR 的色彩
        rtd.colorFormat = shouldUseHDRColorRT ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32; // we need alpha! (通常 LDR 就够了，忽略 HDR 是可以接受)
        cmd.GetTemporaryRT(_SSPR_ColorRT_pid, rtd);

        // 打包数据 RT
        if (ShouldUseSinglePassUnsafeAllowFlickeringDirectResolve())
        {
            // 如果是移动端 使用 unsafe 方法
            // posWSyRT：用于与 posWSy 比较测试，就像常规深度缓冲区的概念一样
            rtd.colorFormat = RenderTextureFormat.RFloat;
            cmd.GetTemporaryRT(_SSPR_PosWSyRT_pid, rtd);
        }
        else
        {
            // 如果是 编辑器 / PC，使用正确的方法
            rtd.colorFormat = RenderTextureFormat.RInt;
            cmd.GetTemporaryRT(_SSPR_PackedDataRT_pid, rtd);
        }
    }

    public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
    {
        CommandBuffer cb = CommandBufferPool.Get("SSPR");

        int dispatchThreadGroupXCount = RTWidth / SHADER_NUMTHREAD_X;
        int dispatchThreadGroupYCount = RTHeight / SHADER_NUMTHREAD_Y;
        int dispatchThreadGroupZCount = 1;

        if (settings.ShouldRenderSSPR)
        {
            cb.SetComputeVectorParam(cs, Shader.PropertyToID("_RTSize"), new Vector2(RTWidth, RTHeight));
            cb.SetComputeFloatParam(cs, Shader.PropertyToID("_HorizontalPlaneHeightWS"), settings.HorizontalReflectionPlaneHeightWS);

            cb.SetComputeFloatParam(cs, Shader.PropertyToID("_FadeOutScreenBorderWidthVerticle"), settings.FadeOutScreenBorderWidthVerticle);
            cb.SetComputeFloatParam(cs, Shader.PropertyToID("_FadeOutScreenBorderWidthHorizontal"), settings.FadeOutScreenBorderWidthHorizontal);
            cb.SetComputeVectorParam(cs, Shader.PropertyToID("_CameraDirection"), renderingData.cameraData.camera.transform.forward);
            cb.SetComputeFloatParam(cs, Shader.PropertyToID("_ScreenLRStretchIntensity"), settings.ScreenLRStretchIntensity);
            cb.SetComputeFloatParam(cs, Shader.PropertyToID("_ScreenLRStretchThreshold"), settings.ScreenLRStretchThreshold);
            cb.SetComputeVectorParam(cs, Shader.PropertyToID("_FinalTintColor"), settings.TintColor);

            // 在 metal 上，UNITY_MATRIX_VP是不正确的，所以统一手动计算正确的 VP 矩阵传递给 computeShader
            Camera camera = renderingData.cameraData.camera;
            Matrix4x4 VP = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
            cb.SetComputeMatrixParam(cs, "_VPMatrix", VP);

            if (useMobliePath)
            {
                // Mobile Path (Android GLES / Metal)
                /* 一次 dispatch 里直接写最终反射颜色，兼容性更好、开销更低
                 * 但有并发写冲突，所以可能闪烁
                 */

                // kernel MobilePathSinglePassColorRTDirectResolve
                int kernel_MobilePathSinglePassColorRTDirectResolve = cs.FindKernel("MobilePathSinglePassColorRTDirectResolve");
                cb.SetComputeTextureParam(cs, kernel_MobilePathSinglePassColorRTDirectResolve, "ColorRT", _SSPR_ColorRT_rti);
                cb.SetComputeTextureParam(cs, kernel_MobilePathSinglePassColorRTDirectResolve, "PosWSyRT", _SSPR_PosWSyRT_rti);
                cb.SetComputeTextureParam(cs, kernel_MobilePathSinglePassColorRTDirectResolve, "_CameraOpaqueTexture", renderingData.cameraData.renderer.cameraColorTargetHandle);
                cb.SetComputeTextureParam(cs, kernel_MobilePathSinglePassColorRTDirectResolve, "_CameraDepthTexture", renderingData.cameraData.renderer.cameraDepthTargetHandle);
                cb.DispatchCompute(cs, kernel_MobilePathSinglePassColorRTDirectResolve, dispatchThreadGroupXCount, dispatchThreadGroupYCount, dispatchThreadGroupZCount);
            }
            else
            {
                // Non-Mobile Path (PC/console)
                /* 先原子地选出 “胜者像素”，再单独 resolve 到颜色，结果稳定不闪
                 * 但依赖 RInt + InterlockedMin，很多移动端 / Metal 不可靠
                 */

                // kernel NonMobilePathClear
                int kernel_NonMobilePathClear = cs.FindKernel("NonMobilePathClear");
                cb.SetComputeTextureParam(cs, kernel_NonMobilePathClear, "HashRT", _SSPR_PackedDataRT_rti);
                cb.SetComputeTextureParam(cs, kernel_NonMobilePathClear, "ColorRT", _SSPR_ColorRT_rti);
                cb.DispatchCompute(cs, kernel_NonMobilePathClear, dispatchThreadGroupXCount, dispatchThreadGroupYCount, dispatchThreadGroupZCount);

                // kernel NonMobilePathRenderHashRT
                int kernel_NonMobilePathRenderHashRT = cs.FindKernel("NonMobilePathRenderHashRT");
                cb.SetComputeTextureParam(cs, kernel_NonMobilePathRenderHashRT, "HashRT", _SSPR_PackedDataRT_rti);
                cb.SetComputeTextureParam(cs, kernel_NonMobilePathRenderHashRT, "_CameraDepthTexture", renderingData.cameraData.renderer.cameraDepthTargetHandle);

                cb.DispatchCompute(cs, kernel_NonMobilePathRenderHashRT, dispatchThreadGroupXCount, dispatchThreadGroupYCount, dispatchThreadGroupZCount);

                // resolve to ColorRT
                int kernel_NonMobilePathResolveColorRT = cs.FindKernel("NonMobilePathResolveColorRT");
                cb.SetComputeTextureParam(cs, kernel_NonMobilePathResolveColorRT, "_CameraOpaqueTexture", renderingData.cameraData.renderer.cameraColorTargetHandle);
                cb.SetComputeTextureParam(cs, kernel_NonMobilePathResolveColorRT, "ColorRT", _SSPR_ColorRT_rti);
                cb.SetComputeTextureParam(cs, kernel_NonMobilePathResolveColorRT, "HashRT", _SSPR_PackedDataRT_rti);
                cb.DispatchCompute(cs, kernel_NonMobilePathResolveColorRT, dispatchThreadGroupXCount, dispatchThreadGroupYCount, dispatchThreadGroupZCount);
            }

            // optional shared pass to improve result only: fill RT hole
            if (settings.ApplyFillHoleFix)
            {
                int kernel_FillHoles = cs.FindKernel("FillHoles");
                cb.SetComputeTextureParam(cs, kernel_FillHoles, "ColorRT", _SSPR_ColorRT_rti);
                if (!useMobliePath)
                    cb.SetComputeTextureParam(cs, kernel_FillHoles, "PackedDataRT", _SSPR_PackedDataRT_rti);
                cb.DispatchCompute(cs, kernel_FillHoles, Mathf.CeilToInt(dispatchThreadGroupXCount / 2f), Mathf.CeilToInt(dispatchThreadGroupYCount / 2f), dispatchThreadGroupZCount);
            }

            // 设置全局反射结果 _SSPR_ColorRT，rgb 是反射颜色，a 是 mask
            cb.SetGlobalTexture(_SSPR_ColorRT_pid, _SSPR_ColorRT_rti);
            cb.EnableShaderKeyword("_SSPR");
        }
        else
        {
            cb.DisableShaderKeyword("_SSPR");
        }

        context.ExecuteCommandBuffer(cb);
        CommandBufferPool.Release(cb);

        // 使用 LightMode “SSPR” 绘制对象，该物体将采样 _SSPR_ColorRT
        DrawingSettings drawingSettings = CreateDrawingSettings(lightMode_SSPR_sti, ref renderingData, SortingCriteria.CommonOpaque);
        FilteringSettings filteringSettings = new FilteringSettings(RenderQueueRange.all);
        context.DrawRenderers(renderingData.cullResults, ref drawingSettings, ref filteringSettings);
    }

    public override void FrameCleanup(CommandBuffer cmd)
    {
        RTWidth = 0;
        RTHeight = 0;

        cmd.ReleaseTemporaryRT(_SSPR_ColorRT_pid);

        if (useMobliePath)
            cmd.ReleaseTemporaryRT(_SSPR_PosWSyRT_pid);
        else
            cmd.ReleaseTemporaryRT(_SSPR_PackedDataRT_pid);
    }


    int GetRTHeight(int setHeight)
    {
        return Mathf.CeilToInt(setHeight / (float)SHADER_NUMTHREAD_Y) * SHADER_NUMTHREAD_Y;
    }

    int GetRTWidth(int height)
    {
        float aspect = (float)Screen.width / Screen.height;
        return Mathf.CeilToInt(height * aspect / (float)SHADER_NUMTHREAD_X) * SHADER_NUMTHREAD_X;
    }

    /// 平台兼容性检测；ture => 使用单行程遍，允许闪烁现象出现
    bool ShouldUseSinglePassUnsafeAllowFlickeringDirectResolve()
    {
        if (settings.DefaultIsNonMobilePath)
        {
            useMobliePath = false;
        }
        else
        {
            useMobliePath = true;
            return useMobliePath;
        }


        if (settings.EnablePerPlatformAutoSafeGuard)
        {
            // 如果不支持 RInt RT，返回 true
            if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RInt))
            {
                useMobliePath = true;
                return useMobliePath;
            }

            // 如果是 Metal，返回 true
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Metal)
            {
                useMobliePath = true;
                return useMobliePath;
            }

#if UNITY_ANDROID
                // 如果使用 RenderTextureFormat，三星galaxy A70(adre 612) 将会失败：computeShader 中的 RInt + InterlockedMin()
                // 但是联想 S5(Adreno506) 没错，WTF？？？（原文就这么写的）
                // 因为 android 设备之间的行为是不同的，假设所有的 android 使用 RenderTextureFormat 都是不安全的：computeShader 中的 RInt + InterlockedMin()
                // 所以安卓总是走移动端路径
                return true;
#endif
        }
        return useMobliePath;
    }
}