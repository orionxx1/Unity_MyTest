using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;


[Serializable]
internal class PerObjectShadowSettings
{
    internal enum CollectMode
    { 
        ByTag,      // 通过标签收集物体
        Manually,   // 手动收集物体
    }
    
    internal enum UpdateMode
    {
        OnInit,             // 初始化时
        FrameInterval,      // 每帧更新
        Manually,           // 手动更新
    }
    
    public enum PerObjectShadowResolution
    {
        _256 = 256,

        _512 = 512,

        _1024 = 1024,

        _2048 = 2048,

        _4096 = 4096
    }

    internal enum BiasSource
    {
        MainLight,  // 读取主光 / URP Asset 的 Depth Bias 与 Normal Bias
        Custom,     // 使用下方自定义参数
    }

    // Parameters
    [Header("BaseData")]
    [Range(0, 32)]
    [SerializeField] internal int MaxObjectsCount = 32;
    [Range(1.0f, 20.0f)]
    [SerializeField] internal float farPlaneScale = 10.0f;
    [SerializeField] internal PerObjectShadowResolution shadowMapResolution = PerObjectShadowResolution._512;   // 单块 Tile 的目标分辨率
    [SerializeField] internal CollectMode collectMode = CollectMode.ByTag;
    [SerializeField] internal string tag;
    [SerializeField] internal LayerMask excludeLayerMask;

    [Header("Performance")]
    [SerializeField] internal bool FrustumCulling = true;       // 相机视锥外物体跳过渲染
    [SerializeField] internal UpdateMode updateMode = UpdateMode.FrameInterval;
    [Range(1, 60)]
    [SerializeField] internal int ObjectsListUpdateInterval = 10;    // 值需要设置为 ShadowMatrixUpdateInterval 的倍数
    [Range(1, 60)]
    [SerializeField] internal int ShadowMatrixUpdateInterval = 2;

    [Header("Bias")]
    [SerializeField] internal BiasSource biasSource = BiasSource.Custom;
    [Tooltip("光栅化 Depth Bias（vkCmdSetDepthBias constant），对应 CommandBuffer.SetGlobalDepthBias 的 bias。URP 默认 1。")]
    [SerializeField] internal float customRasterizerDepthBias = 1.0f;
    [Tooltip("光栅化 Slope Bias（vkCmdSetDepthBias slope），对应 CommandBuffer.SetGlobalDepthBias 的 slopeBias。URP 默认 2.5。")]
    [SerializeField] internal float customRasterizerSlopeBias = 2.5f;
    [Tooltip("Shader Depth Bias，含义与灯光 Depth Bias 相同，会再乘上当前 tile 的 texel 大小。")]
    [SerializeField] internal float customShaderDepthBias = 0.05f;
    [Tooltip("Shader Normal Bias，含义与灯光 Normal Bias 相同，会再乘上当前 tile 的 texel 大小。")]
    [SerializeField] internal float customShaderNormalBias = 0.4f;

    [Header("ScreenSpaceShadows")]
    [SerializeField] internal bool ObjectsScreenSpaceShadows = false;
    [SerializeField] internal SoftShadowQuality softShadowQuality = SoftShadowQuality.Low;

    public int GetEquivalentShadowMapResolution()
    {
        switch (shadowMapResolution)
        {
            case PerObjectShadowResolution._256:
                return 256;
            case PerObjectShadowResolution._512:
                return 512;
            case PerObjectShadowResolution._1024:
                return 1024;
            case PerObjectShadowResolution._2048:
                return 2048;
            case PerObjectShadowResolution._4096:
                return 4096;
            default: // backup
                return 1024;
        }
    }
}


[DisallowMultipleRendererFeature("Per Object Shadow Feature")]
[Tooltip("Per Object Shadow")]
public class PerObjectShadowFeature : ScriptableRendererFeature
{
    // Serialized Fields
    [SerializeField, HideInInspector] private Shader m_Shader = null;
    [SerializeField] private PerObjectShadowSettings m_Settings = new PerObjectShadowSettings();

    // Private Fields
    private Material m_Material;
    private PerObjectShadowCasterPass m_PerObjectShadowCasterPass = null;
    private PerObjectScreenSpaceShadowsPass m_PerObjectScreenSpaceShadowsPass = null;

    // Constants
    private const string k_ShaderName = "Hidden/PerObjectScreenSpaceShadows";
    private const string k_PerObjectScreenSpaceShadowsKeyword = "_PEROBJECT_SCREENSPACE_SHADOWS";

    public static LayerMask excludeLayer;

    private static PropertyInfo _renderingModeActualProperty = null;

    public override void Create()
    {
        if (m_PerObjectShadowCasterPass == null)
            m_PerObjectShadowCasterPass = new PerObjectShadowCasterPass();
        if (m_PerObjectScreenSpaceShadowsPass == null)
            m_PerObjectScreenSpaceShadowsPass = new PerObjectScreenSpaceShadowsPass();

        LoadMaterial();

        m_PerObjectShadowCasterPass.renderPassEvent = RenderPassEvent.BeforeRenderingShadows;
        m_PerObjectScreenSpaceShadowsPass.renderPassEvent = RenderPassEvent.AfterRenderingGbuffer;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        // Default to native main-light shadow sampling. Only enable the extra
        // screen-space sample when this camera actually enqueues the SSS pass.
        Shader.DisableKeyword(k_PerObjectScreenSpaceShadowsKeyword);

        UniversalRenderer univRenderer = renderer as UniversalRenderer;
        if (univRenderer == null)
            return;

        RenderingMode actualMode = GetActualRenderingMode(univRenderer);
        if (actualMode != RenderingMode.Deferred)
            return;

        if (!LoadMaterial())
        {
            Debug.LogErrorFormat(
                "{0}.AddRenderPasses(): Missing material. {1} render pass will not be added. Check for missing reference in the renderer resources.",
                GetType().Name, name);
            return;
        }

        excludeLayer = m_Settings.excludeLayerMask;

        if (m_PerObjectShadowCasterPass.Setup(m_Settings, ref renderingData))
        {
            renderer.EnqueuePass(m_PerObjectShadowCasterPass);

            if (m_Settings.ObjectsScreenSpaceShadows)
            {
                var objectsShadowDataList = m_PerObjectShadowCasterPass.GetObjectsShadowDataList();
                var validObjectNum = m_PerObjectShadowCasterPass.GetValidObjectsNum();
                if (m_PerObjectScreenSpaceShadowsPass.Setup(m_Settings, m_Material, ref objectsShadowDataList, validObjectNum))
                {
                    renderer.EnqueuePass(m_PerObjectScreenSpaceShadowsPass);
                    Shader.EnableKeyword(k_PerObjectScreenSpaceShadowsKeyword);
                }
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        m_PerObjectShadowCasterPass?.Dispose();
        m_PerObjectShadowCasterPass = null;

        m_PerObjectScreenSpaceShadowsPass?.Dispose();
        m_PerObjectScreenSpaceShadowsPass = null;

        Shader.DisableKeyword(k_PerObjectScreenSpaceShadowsKeyword);
        CoreUtils.Destroy(m_Material);
    }

    private static RenderingMode GetActualRenderingMode(UniversalRenderer renderer)
    {
        if (_renderingModeActualProperty == null)
        {
            _renderingModeActualProperty = typeof(UniversalRenderer).GetProperty(
                "renderingModeActual",
                BindingFlags.NonPublic | BindingFlags.Instance
            );
        }

        if (_renderingModeActualProperty != null)
        {
            return (RenderingMode)_renderingModeActualProperty.GetValue(renderer);
        }

        // 如果获取失败，默认返回 Forward
        return RenderingMode.Forward;
    }

    private bool LoadMaterial()
    {
        if (m_Material != null)
        {
            return true;
        }

        if (m_Shader == null)
        {
            m_Shader = Shader.Find(k_ShaderName);
            if (m_Shader == null)
            {
                return false;
            }
        }

        m_Material = CoreUtils.CreateEngineMaterial(m_Shader);
        m_Material.enableInstancing = true;

        return m_Material != null;
    }
}

