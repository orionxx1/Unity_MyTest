using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;


public class PerObjectShadowCasterPass : ScriptableRenderPass
{
    private static class PerObjectShadowConstantBuffer
    {
        public static int _WorldToShadow;
    }

    private struct ShadowGroupRenderContext
    {
        public PerObjectShadowData shadowGroup;
        public PerObjectShadowData.ShadowCasterDrawCall[] drawCalls;
        public PerObjectShadowSliceData sliceData;
        public Vector4 shadowBias;
        public VisibleLight shadowLight;
    }

    private static string m_ProfilerTag = "PerObjectShadow";
    private static ProfilingSampler m_ProfilingSampler = new ProfilingSampler(m_ProfilerTag);

    private PerObjectShadowSettings m_CurrentSettings;
    private List<PerObjectShadowData> m_ObjectsShadowDataList;
    private int m_CollectedObjectsNum = 0;
    private int m_ValidObjectsNum = 0;
    /// Summary:    m_ObjectsListUpdateStamp controls UpdataObjectsShadowDataList() timing;
    /// Values:     0: update; <0: noupdate; >0: interval--;
    /// Note:       "Manually" UpdateMode should implements a public method;
    private int m_ObjectsListUpdateStamp = 0;        // 跟新物体列表帧间隔
    private int m_ShadowMatrixUpdateInterval = 0;    // 跟新 ShadowMap 矩阵帧间隔
    private int m_PerObjectShadowmapID;
    private RTHandle m_PerObjectShadowMapTexture;

    private Matrix4x4[] m_PerObjectShadowMatrices;

    private const int k_ShadowmapBufferBits = 16;


    internal PerObjectShadowCasterPass()
    {
        m_CurrentSettings = new PerObjectShadowSettings();
        m_ObjectsListUpdateStamp = 0;
        m_ShadowMatrixUpdateInterval = 0;

        EnsureShadowMatricesCapacity(m_CurrentSettings.MaxObjectsCount);

        PerObjectShadowConstantBuffer._WorldToShadow = Shader.PropertyToID("_PerObjectWorldToShadowArray");

        m_PerObjectShadowmapID = Shader.PropertyToID("_PerObjectShadowmapTexture");
    }

    public void Dispose()
    {
        m_PerObjectShadowMapTexture?.Release();
    }

    /// <summary>
    /// Sets up the pass.
    /// </summary>
    /// <returns>True if the pass should be enqueued, otherwise false.</returns>
    internal bool Setup(PerObjectShadowSettings settings, ref RenderingData renderingData)
    {
        if (settings.collectMode == PerObjectShadowSettings.CollectMode.ByTag
            && string.IsNullOrEmpty(settings.tag))
        {
            // TODO: Check tags not defined
            return false;
        }
        m_CurrentSettings = settings;

        // MainLight directional check.
        int shadowLightIndex = renderingData.lightData.mainLightIndex;
        if (shadowLightIndex == -1)
            return false;

        VisibleLight shadowLight = renderingData.lightData.visibleLights[shadowLightIndex];
        Light light = shadowLight.light;
        if (light.shadows == LightShadows.None)
            return false;

        if (shadowLight.lightType != LightType.Directional)
        {
            Debug.LogWarning("Only directional lights are supported as main light.");
        }

        // No input
        //ConfigureInput()

        SetupObjectsShadowDataList(m_CurrentSettings, light, settings.farPlaneScale);

        UpdateShadowGroupCulling(settings, renderingData.cameraData.camera);

        // Resolution calculate
        int resolutionSetting = m_CurrentSettings.GetEquivalentShadowMapResolution();
        Vector2Int resolution = PerObjectShadowUtils.GetPerObjectShadowMapResolution(resolutionSetting, m_ValidObjectsNum);
        int tileResolution = PerObjectShadowUtils.GetPerObjectTileResolutionInAtlas(resolution.x, resolution.y, m_ValidObjectsNum);

        UpdateShadowGroupSliceData(light, settings.farPlaneScale, resolution, tileResolution);

        // RTHandle.ReAllocateIfNeeded
        ShadowUtils.ShadowRTReAllocateIfNeeded(ref m_PerObjectShadowMapTexture, resolution.x, resolution.y, k_ShadowmapBufferBits, name: "_PerObjectShadowmapTexture");


#if PER_OBJECT_SHADOW_DEBUG
            if (m_ObjectsListUpdateStamp == settings.updateFrameInterval)
            {
                string debugString = renderingData.cameraData.cameraType + "------------\n";
                debugString += ("Resolution: " + resolution.x + "x" + resolution.y + " TileResolution: " + tileResolution) + "\n";
                debugString += ("CollectedObjectsNum: " + m_CollectedObjectsNum + " ValidObjectsNum:" + m_ValidObjectsNum) + "\n";
                debugString += ("Count: " + m_ObjectsShadowDataList.Count + ",Capacity: " + m_ObjectsShadowDataList.Capacity) + "\n";
                Debug.Log(debugString);
            }
#endif
        return true;
    }

    internal void UpdateShadowGroupCulling(PerObjectShadowSettings settings, Camera camera)
    {
        m_ValidObjectsNum = m_CollectedObjectsNum;
        if (!settings.FrustumCulling || camera == null)
            return;

        Plane[] frustumPlanes = GeometryUtility.CalculateFrustumPlanes(camera);
        for (int i = 0; i < m_CollectedObjectsNum; i++)
        {
            Vector3 sphereCenter;
            float sphereRadius;
            PerObjectShadowData data = m_ObjectsShadowDataList[i];

            if (data == null || !data.IsDataValid())
                continue;

            data.GetCullingSphere(out sphereCenter, out sphereRadius);

            bool isCulled = PerObjectShadowUtils.ObjectShadowCameraFrustumSphereCulling(frustumPlanes, sphereCenter, sphereRadius);
            data.SetCulledState(isCulled);
            if (isCulled)
                m_ValidObjectsNum--;
        }
    }

    internal void UpdateShadowGroupSliceData(Light light, float farPlaneScale, Vector2Int atlasResolution, int tileResolution)
    {
        int tileIndex = 0;
        for (int i = 0; i < m_CollectedObjectsNum; i++)
        {
            PerObjectShadowData data = m_ObjectsShadowDataList[i];
            if (data == null || !data.IsDataValid() || data.IsCulled())
                continue;

            PerObjectShadowUtils.ExtractDirectionalLightMatrix(tileIndex, light, data.bounds, farPlaneScale,
                atlasResolution.x, atlasResolution.y, tileResolution, out data.sliceData);
            tileIndex++;
        }
    }

    /// <summary>
    /// 初始化列表, If update timeing: 收集游戏对象，计算剔除球
    /// </summary>
    /// <returns>没有被剔除的对象可能没有被收集，而收集的对象可能最终被剔除</returns>
    internal bool SetupObjectsShadowDataList(PerObjectShadowSettings settings, Light light, float farPlaneScale)
    {
        if (!InitObjectsShadowDataList(settings.MaxObjectsCount, ref m_ObjectsShadowDataList))
            return false;

        EnsureShadowMatricesCapacity(settings.MaxObjectsCount);

        if (m_ObjectsListUpdateStamp == 0)
        {
            // Update group roots.
            UpdateObjectsShadowDataList(settings, ref m_ObjectsShadowDataList);
            RefreshShadowGroupRenderers();
            m_ObjectsListUpdateStamp = -1;
        }

        if (m_ShadowMatrixUpdateInterval == 0)
        {
            UpdateShadowGroupBoundsAndCullingSphere(light, farPlaneScale);
            m_ShadowMatrixUpdateInterval = -1;
        }

        switch (settings.updateMode)
        {
            case PerObjectShadowSettings.UpdateMode.OnInit:
                break;
            case PerObjectShadowSettings.UpdateMode.FrameInterval:
                m_ObjectsListUpdateStamp = m_ObjectsListUpdateStamp < 0 ?
                                        settings.ObjectsListUpdateInterval : m_ObjectsListUpdateStamp - 1;
                m_ShadowMatrixUpdateInterval = m_ShadowMatrixUpdateInterval < 0 ?
                                        settings.ShadowMatrixUpdateInterval : m_ShadowMatrixUpdateInterval - 1;
                break;
            case PerObjectShadowSettings.UpdateMode.Manually:
                break;
            default:
                break;
        }

        return true;
    }

    internal void RefreshShadowGroupRenderers()
    {
        if (m_ObjectsShadowDataList == null)
            return;

        foreach (PerObjectShadowData data in m_ObjectsShadowDataList)
        {
            if (data == null)
                continue;

            data.RefreshRenderersIfNeeded(PerObjectShadowFeature.excludeLayer);
        }
    }

    internal void UpdateShadowGroupBoundsAndCullingSphere(Light light, float farPlaneScale)
    {
        if (m_ObjectsShadowDataList == null)
            return;

        foreach (PerObjectShadowData data in m_ObjectsShadowDataList)
        {
            if (data == null)
                continue;

            data.RefreshRenderersIfNeeded(PerObjectShadowFeature.excludeLayer);
            if (!data.IsDataValid())
                continue;

            data.MarkBoundsDirty();
            if (data.NeedsBoundsRefresh())
                data.UpdateBounds();

            Vector3 sphereCenter;
            float sphereRadius;
            PerObjectShadowUtils.ComputePerObjectShadowCullingSphere(light, data.bounds, farPlaneScale, out sphereCenter, out sphereRadius);

            data.SetCullingSphere(sphereCenter, sphereRadius);
        }
    }

    /// <summary>
    /// 初始化对象阴影数据列表
    /// </summary>
    internal bool InitObjectsShadowDataList(int maxSize, ref List<PerObjectShadowData> objShadowDataList)
    {
        bool shouldInit = false;
        if (objShadowDataList == null)
        {
            objShadowDataList = new List<PerObjectShadowData>(maxSize);
            shouldInit = true;
        }

        if (objShadowDataList.Capacity != maxSize)
        {
            objShadowDataList.Clear();
            objShadowDataList.Capacity = maxSize;
            shouldInit = true;
        }

        if (shouldInit)
        {
            for (int i = 0; i < objShadowDataList.Capacity; i++)
            {
                objShadowDataList.Add(new PerObjectShadowData());
            }
        }

        return objShadowDataList != null && objShadowDataList.Capacity == maxSize;
    }

    /// <summary>
    /// 创健/跟新 影子矩阵容量
    /// </summary>
    internal void EnsureShadowMatricesCapacity(int maxSize)
    {
        if (m_PerObjectShadowMatrices == null || m_PerObjectShadowMatrices.Length != maxSize)
            m_PerObjectShadowMatrices = new Matrix4x4[maxSize];
    }

    internal bool UpdateObjectsShadowDataList(PerObjectShadowSettings settings, ref List<PerObjectShadowData> objShadowDataList)
    {
        m_CollectedObjectsNum = PerObjectShadowUtils.CollectGameObjects(settings.tag, ref objShadowDataList);

        return true;
    }

    public override void Configure(CommandBuffer cmd, RenderTextureDescriptor cameraTextureDescriptor)
    {
        ConfigureTarget(m_PerObjectShadowMapTexture);
        ConfigureClear(ClearFlag.All, Color.black);
    }

    public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
    {

        RenderPerObjectTileShadowmap(ref context, ref renderingData);

        // 原始
        //renderingData.commandBuffer.SetGlobalTexture(m_PerObjectShadowmapID, m_PerObjectShadowMapTexture.nameID);

        CommandBuffer cmd = CommandBufferPool.Get(m_ProfilerTag);
        cmd.SetGlobalTexture(m_PerObjectShadowmapID, m_PerObjectShadowMapTexture.nameID);
        context.ExecuteCommandBuffer(cmd);
        CommandBufferPool.Release(cmd);
    }

    /// <summary>
    /// Render each tile shadow in atlas
    /// </summary>
    /// <param name="context"></param>
    /// <param name="renderingData"></param>
    internal void RenderPerObjectTileShadowmap(ref ScriptableRenderContext context, ref RenderingData renderingData)
    {
        var lightData = renderingData.lightData;

        int shadowLightIndex = lightData.mainLightIndex;
        if (shadowLightIndex == -1)
            return;

        VisibleLight shadowLight = lightData.visibleLights[shadowLightIndex];

        var cmd = CommandBufferPool.Get(m_ProfilerTag);
        using (new ProfilingScope(cmd, m_ProfilingSampler))
        {
            // Need to start by setting the Camera position as that is not set for passes executed before normal rendering
            //cmd.SetGlobalVector(ShaderPropertyId.worldSpaceCameraPos, renderingData.cameraData.worldSpaceCameraPos);
            cmd.SetGlobalVector(Shader.PropertyToID("_WorldSpaceCameraPos"), renderingData.cameraData.worldSpaceCameraPos);

            PerObjectShadowUtils.GetRasterizerDepthBias(m_CurrentSettings, shadowLight.light, out float rasterizerBias, out float rasterizerSlopeBias);
            cmd.SetGlobalDepthBias(rasterizerBias, rasterizerSlopeBias);

            for (int i = 0; i < m_ObjectsShadowDataList.Count; i++)
            {
                PerObjectShadowData shadowGroup = m_ObjectsShadowDataList[i];
                if (shadowGroup == null || !shadowGroup.IsDataValid() || shadowGroup.IsCulled())
                    continue;

                ShadowGroupRenderContext shadowGroupContext;
                if (!TryBuildShadowGroupRenderContext(shadowGroup, ref shadowLight, shadowLightIndex, ref renderingData, out shadowGroupContext))
                    continue;

                RecordShadowGroupSlice(ref shadowGroupContext, cmd);
            }

            //cmd.SetGlobalDepthBias(0.0f, 0.0f);

            SetupPerObjectShadowReceiverConstants(cmd, ref shadowLight);
        }

        context.ExecuteCommandBuffer(cmd);
        CommandBufferPool.Release(cmd);

        return;
    }

    private bool TryBuildShadowGroupRenderContext(PerObjectShadowData shadowGroup, ref VisibleLight shadowLight, int shadowLightIndex,
        ref RenderingData renderingData, out ShadowGroupRenderContext shadowGroupContext)
    {
        shadowGroupContext = default;
        PerObjectShadowData.ShadowCasterDrawCall[] drawCalls = shadowGroup.GetShadowCasterDrawCalls();
        if (drawCalls == null || drawCalls.Length == 0)
        {
            Debug.LogError("Object has no renderers");
            return false;
        }

        var sliceData = shadowGroup.sliceData;
        Vector4 shadowBias = PerObjectShadowUtils.GetShadowBias(m_CurrentSettings, ref shadowLight, shadowLightIndex, ref renderingData.shadowData, sliceData.projectionMatrix, sliceData.resolution);
        shadowGroupContext.shadowGroup = shadowGroup;
        shadowGroupContext.drawCalls = drawCalls;
        shadowGroupContext.sliceData = sliceData;
        shadowGroupContext.shadowBias = shadowBias;
        shadowGroupContext.shadowLight = shadowLight;
        return true;
    }

    private void RecordShadowGroupSlice(ref ShadowGroupRenderContext shadowGroupContext, CommandBuffer cmd)
    {
        PerObjectShadowUtils.SetupShadowCasterConstantBuffer(cmd, ref shadowGroupContext.shadowLight, shadowGroupContext.shadowBias);
        var sliceData = shadowGroupContext.sliceData;
        PerObjectShadowUtils.SetupPerObjectShadowSlice(cmd, ref sliceData, sliceData.projectionMatrix, sliceData.viewMatrix);
        PerObjectShadowUtils.RecordPerObjectShadowDrawCalls(shadowGroupContext.drawCalls, cmd);
        PerObjectShadowUtils.CleanupPerObjectShadowSlice(cmd);
    }

    /// <summary>
    /// Setup ShadowReceiver Constants
    /// </summary>
    /// <param name="cmd"></param>
    /// <param name="shadowLight"></param>
    internal void SetupPerObjectShadowReceiverConstants(CommandBuffer cmd, ref VisibleLight shadowLight)
    {
        int matricesIndex = 0;
        foreach (PerObjectShadowData data in m_ObjectsShadowDataList)
        {
            if (data == null || !data.IsDataValid() || data.IsCulled())
                continue;
            m_PerObjectShadowMatrices[matricesIndex] = data.sliceData.shadowTransform;
            matricesIndex++;
        }

        for (int i = matricesIndex; i < m_PerObjectShadowMatrices.Length; i++)
        {
            m_PerObjectShadowMatrices[i] = Matrix4x4.zero;
        }


        cmd.SetGlobalMatrixArray(PerObjectShadowConstantBuffer._WorldToShadow, m_PerObjectShadowMatrices);
    }

    /// <summary>
    /// ObjectsShadowDataList used for shadow projector
    /// </summary>
    /// <returns>Null if no perobjectshadow data</returns>
    public List<PerObjectShadowData> GetObjectsShadowDataList()
    {
        if (m_ObjectsShadowDataList == null || m_ObjectsShadowDataList.Count == 0)
        {
            return null;
        }
        return m_ObjectsShadowDataList;
    }

    public int GetValidObjectsNum()
    {
        return m_ValidObjectsNum;
    }
}
