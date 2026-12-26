using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 阴影切片数据，复制的 ShadowUtils ShadowSliceData
/// </summary>
public struct PerObjectShadowSliceData
{
    /// <summary>
    /// The view matrix.
    /// </summary>
    public Matrix4x4 viewMatrix;

    /// <summary>
    /// The projection matrix.
    /// </summary>
    public Matrix4x4 projectionMatrix;

    /// <summary>
    /// The shadow transform matrix.
    /// </summary>
    public Matrix4x4 shadowTransform;

    /// <summary>
    /// The shadow projector frustum to world matrix.
    /// </summary>
    public Matrix4x4 shadowToWorldMatrix;

    /// <summary>
    /// The shadowcoord in shadowmap scale and offset.
    /// </summary>
    public Vector4 uvScaleOffset;

    /// <summary>
    /// The X offset to the shadow map.
    /// </summary>
    public int offsetX;

    /// <summary>
    /// The Y offset to the shadow map.
    /// </summary>
    public int offsetY;

    /// <summary>
    /// The maximum tile resolution in an Atlas.
    /// </summary>
    public int resolution;

    /// <summary>
    /// Clears and resets the data.
    /// </summary>
    public void Clear()
    {
        viewMatrix = Matrix4x4.identity;
        projectionMatrix = Matrix4x4.identity;
        shadowTransform = Matrix4x4.identity;
        shadowToWorldMatrix = Matrix4x4.identity;
        offsetX = offsetY = 0;
        resolution = 1024;
    }
}

/// <summary>
/// 物体阴影数据
/// </summary>
public class PerObjectShadowData
{
    public struct ShadowCasterDrawCall
    {
        public Renderer renderer;
        public Material material;
        public int submeshIndex;
        public int shadowCasterPass;
    }

    private sealed class ShadowCasterDrawCallComparer : IComparer<ShadowCasterDrawCall>
    {
        public int Compare(ShadowCasterDrawCall x, ShadowCasterDrawCall y)
        {
            int materialCompare = CompareUnityObjects(x.material, y.material);
            if (materialCompare != 0)
                return materialCompare;

            int rendererCompare = CompareUnityObjects(x.renderer, y.renderer);
            if (rendererCompare != 0)
                return rendererCompare;

            return x.submeshIndex.CompareTo(y.submeshIndex);
        }

        static int CompareUnityObjects(UnityEngine.Object a, UnityEngine.Object b)
        {
            int aId = a != null ? a.GetInstanceID() : 0;
            int bId = b != null ? b.GetInstanceID() : 0;
            return aId.CompareTo(bId);
        }
    }

    private static readonly ShadowCasterDrawCallComparer s_ShadowCasterDrawCallComparer = new ShadowCasterDrawCallComparer();

    private GameObject m_RootObject = null;
    private Renderer[] m_Renderers;
    private ShadowCasterDrawCall[] m_ShadowCasterDrawCalls;
    private Vector3 m_CullingSphereCenter;
    private float m_CullingSphereRadius;
    private bool m_RenderersDirty;
    private bool m_BoundsDirty;

    // Per Frame Data
    public Bounds bounds;
    public PerObjectShadowSliceData sliceData;
    private bool m_IsCulled;

    public PerObjectShadowData()
    {
        bounds = new Bounds(Vector3.zero, Vector3.zero);
        sliceData = new PerObjectShadowSliceData();
        m_IsCulled = false;

        m_CullingSphereCenter = Vector3.zero;
        m_CullingSphereRadius = 0;
        m_RenderersDirty = true;
        m_BoundsDirty = true;
    }

    /// <summary>
    /// 绑定角色根节点
    /// </summary>
    public void SetRootObject(GameObject gameObject)
    {
        if (m_RootObject != gameObject)
        {
            m_RootObject = gameObject;
            MarkRenderersDirty();
        }

        m_IsCulled = false;
    }

    public void MarkRenderersDirty()
    {
        m_RenderersDirty = true;
        m_BoundsDirty = true;
    }

    public void MarkBoundsDirty()
    {
        m_BoundsDirty = true;
    }

    public bool NeedsRendererRefresh() => m_RenderersDirty;

    public bool NeedsBoundsRefresh() => m_BoundsDirty;

    /// <summary>
    /// 刷新角色下所有有效 Renderer 缓存
    /// </summary>
    public void RefreshRenderersIfNeeded(LayerMask excludeLayerMask)
    {
        if (!m_RenderersDirty)
            return;

        RefreshRenderers(excludeLayerMask);
    }

    /// <summary>
    /// 强制刷新角色下所有有效 Renderer 缓存
    /// </summary>
    public void RefreshRenderers(LayerMask excludeLayerMask)
    {
        if (m_RootObject == null)
        {
            m_Renderers = null;
            m_ShadowCasterDrawCalls = null;
            m_RenderersDirty = false;
            m_BoundsDirty = true;
            return;
        }

        List<Renderer> renderersList = new List<Renderer>();
        List<ShadowCasterDrawCall> drawCallList = new List<ShadowCasterDrawCall>();

        Renderer[] candidates = m_RootObject.GetComponentsInChildren<Renderer>();
        for (int i = 0; i < candidates.Length; i++)
        {
            Renderer renderer = candidates[i];
            if (!ShouldIncludeRenderer(renderer, excludeLayerMask))
                continue;

            int drawCallStart = drawCallList.Count;
            AppendShadowCasterDrawCalls(renderer, drawCallList);
            if (drawCallList.Count == drawCallStart)
                continue;

            renderersList.Add(renderer);
        }

        m_Renderers = renderersList.ToArray();
        drawCallList.Sort(s_ShadowCasterDrawCallComparer);
        m_ShadowCasterDrawCalls = drawCallList.ToArray();

        foreach (Renderer renderer in m_Renderers)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        m_RenderersDirty = false;
        m_BoundsDirty = true;
    }

    static bool IsInLayerMask(GameObject obj, LayerMask mask)
    {
        return ((mask.value & (1 << obj.layer)) > 0);
    }

    static int GetRendererSubmeshCount(Renderer renderer)
    {
        switch (renderer)
        {
            case MeshRenderer meshRenderer:
                MeshFilter meshFilter = meshRenderer.GetComponent<MeshFilter>();
                return meshFilter != null && meshFilter.sharedMesh != null ? meshFilter.sharedMesh.subMeshCount : 0;
            case SkinnedMeshRenderer skinnedMeshRenderer:
                return skinnedMeshRenderer.sharedMesh != null ? skinnedMeshRenderer.sharedMesh.subMeshCount : 0;
            default:
                return 0;
        }
    }

    bool ShouldIncludeRenderer(Renderer renderer, LayerMask excludeLayerMask)
    {
        if (renderer == null)
            return false;

        if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
            return false;

        if (IsInLayerMask(renderer.gameObject, excludeLayerMask))
            return false;

        if (GetRendererSubmeshCount(renderer) <= 0)
            return false;

        return true;
    }

    void AppendShadowCasterDrawCalls(Renderer renderer, List<ShadowCasterDrawCall> drawCallList)
    {
        Material[] sharedMaterials = renderer.sharedMaterials;
        if (sharedMaterials == null || sharedMaterials.Length == 0)
            return;

        int submeshCount = GetRendererSubmeshCount(renderer);
        for (int i = 0; i < submeshCount; ++i)
        {
            Material submeshMaterial = i < sharedMaterials.Length ? sharedMaterials[i] : sharedMaterials[sharedMaterials.Length - 1];
            if (submeshMaterial == null)
                continue;

            int shadowCasterPass = submeshMaterial.FindPass("ShadowCaster");
            if (shadowCasterPass < 0)
                continue;

            drawCallList.Add(new ShadowCasterDrawCall
            {
                renderer = renderer,
                material = submeshMaterial,
                submeshIndex = i,
                shadowCasterPass = shadowCasterPass,
            });
        }
    }

    // 更新包围盒
    public void UpdateBounds()
    {
        if (!IsDataValid())
        {
            bounds = new Bounds(Vector3.zero, Vector3.zero);
            m_BoundsDirty = false;
            return;
        }

        bounds = GetRenderersBounds(m_Renderers);
        m_BoundsDirty = false;
    }

    /// <summary>
    /// 计算 Renderers[] 扩展包围盒
    /// </summary>
    private Bounds GetRenderersBounds(Renderer[] renderers)
    {
        Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
        if (renderers == null || renderers.Length <= 0)
        {
            return bounds;
        }

        bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds;
    }

    public Renderer[] GetRenderers()
    {
        return m_Renderers;
    }

    public ShadowCasterDrawCall[] GetShadowCasterDrawCalls()
    {
        return m_ShadowCasterDrawCalls;
    }

    public void GetCullingSphere(out Vector3 center, out float radius)
    {
        center = Vector3.zero;
        center.x = m_CullingSphereCenter.x;
        center.y = m_CullingSphereCenter.y;
        center.z = m_CullingSphereCenter.z;
        radius = m_CullingSphereRadius;
    }

    public void SetCullingSphere(Vector3 center, float radius)
    {
        m_CullingSphereCenter = center;
        m_CullingSphereRadius = radius;
    }

    public void Clear()
    {
        m_RootObject = null;
        m_Renderers = null;
        m_ShadowCasterDrawCalls = null;
        m_CullingSphereCenter = Vector3.zero;
        m_CullingSphereRadius = 0;
        bounds = new Bounds(Vector3.zero, Vector3.zero);
        sliceData.Clear();
        m_IsCulled = false;
        m_RenderersDirty = true;
        m_BoundsDirty = true;
    }

    public void SetCulledState(bool state)
    {
        m_IsCulled = state;
    }

    /// <summary>
    /// 初始化目标对象是否成功 > 是否有物体和渲染对象
    /// </summary>
    public bool IsDataValid() =>
        m_RootObject != null &&
        m_Renderers != null &&
        m_Renderers.Length > 0 &&
        m_ShadowCasterDrawCalls != null &&
        m_ShadowCasterDrawCalls.Length > 0;
    public bool IsCulled() => m_IsCulled;
}


/// <summary>
/// 物体阴影工具类
/// </summary>
public static class PerObjectShadowUtils
{
    public const int k_MaxObjectsNum = 32;     // 最大物体数量

    /// <summary>
    /// 固定 Tile 排列；大小对应于k_MaxObjects；最多为 4 * 8 排列
    /// </summary>
    private static int[] sliceArray =
    {
        0,  1,  4,  5,  16, 17, 20, 21,
        2,  3,  6,  7,  18, 19, 22, 23,
        8,  9,  12, 13, 24, 25, 28, 29,
        10, 11, 14, 15, 26, 27, 30, 31,
    };

    /// <summary>
    /// Shadow Projector
    /// </summary>
    private static Mesh m_ShadowProjectorMesh;

    public static Mesh shadowProjectorMesh
    {
        get
        {
            // TODO: Why DecalSystem Use 0.5?
            //if (m_ShadowProjectorMesh == null)
            //    m_ShadowProjectorMesh = CoreUtils.CreateCubeMesh(new Vector4(-0.5f, -0.5f, -0.5f, 1.0f), new Vector4(0.5f, 0.5f, 0.5f, 1.0f));
            //return m_ShadowProjectorMesh;
            if (m_ShadowProjectorMesh == null)
                m_ShadowProjectorMesh = CoreUtils.CreateCubeMesh(new Vector4(-1.0f, -1.0f, -1.0f, 1.0f), new Vector4(1.0f, 1.0f, 1.0f, 1.0f));
            return m_ShadowProjectorMesh;
        }
    }

    /// <summary>
    /// 通过 Tag 找物体
    /// </summary>
    public static int CollectGameObjects(string tag, ref List<PerObjectShadowData> objDataList)
    {
        if (string.IsNullOrEmpty(tag))
        {
            Debug.LogWarning("Find gameObjects with tag: " + tag + " is not appropriate");
            return -1;
        }
        if (objDataList == null)
        {
            Debug.LogError("objDataList null");
            return -1;
        }

        GameObject[] objects = GameObject.FindGameObjectsWithTag(tag);
        int loopSize = objects.Length < objDataList.Capacity ? objects.Length : objDataList.Capacity;
        int index = 0;
        for (; index < loopSize; index++)
        {
            GameObject obj = objects[index];
            objDataList[index].SetRootObject(obj);
        }

        // Clear the rest.
        for (; index < objDataList.Capacity; index++)
        {
            objDataList[index].Clear();
        }

        return loopSize;
    }

    /// <summary>
    /// 按 objectsCount 计算 shadowMapResolution 阴影贴图纹理的分辨率
    /// </summary>
    public static Vector2Int GetPerObjectShadowMapResolution(int shadowMapResolution, int tileCount)
    {
        Vector2Int resolution = new Vector2Int(shadowMapResolution, shadowMapResolution);

        // n>>1 = n/2;  n<<1 = n*2
        if (tileCount == 2)
        {
            // width:N height:N/2
            resolution.y = resolution.y >> 1;
        }
        else if (tileCount >= 5 && tileCount <= 8)
        {
            // width:2N height:N
            resolution.x = resolution.x << 1;
        }
        //else if (tileCount >= 9 && tileCount <= 16)
        //{
        //    // width:N height:N
        //}
        else if (tileCount >= 17 && tileCount <= 32)
        {
            // width:2N height:N
            resolution.x = resolution.x << 1;
        }

        return resolution;
    }

    /// <summary>
    /// 计算每个 Tile 的实际分辨率
    /// </summary>
    public static int GetPerObjectTileResolutionInAtlas(int atlasWidth, int atlasHeight, int tileCount)
    {
        int resolution = Mathf.Min(atlasWidth, atlasHeight);
        int currentTileCount = atlasWidth / resolution * atlasHeight / resolution;
        while (currentTileCount < tileCount)
        {
            resolution = resolution >> 1;
            currentTileCount = atlasWidth / resolution * atlasHeight / resolution;
        }

        return resolution;
    }

    public static bool ExtractDirectionalLightMatrix
        (int tileIndex, Light light, Bounds boundsWS, float farPlaneScale, int shadowmapWidth, int shadowmapHeight, int tileResolution, out PerObjectShadowSliceData outSliceData)
    {
        Matrix4x4 viewMatrix;
        Matrix4x4 projMatrix;
        bool success = ComputePerObjectShadowMatrices(light, boundsWS, farPlaneScale, tileResolution, out viewMatrix, out projMatrix);

        var sliceData = new PerObjectShadowSliceData();
        sliceData.viewMatrix = viewMatrix;
        sliceData.projectionMatrix = projMatrix;
        sliceData.shadowTransform = GetShadowTransform(projMatrix, viewMatrix);
        sliceData.shadowToWorldMatrix = GetShadowProjectorToWorldMatrix(projMatrix, viewMatrix);

        Vector2Int offset = ComputeSliceOffset(tileIndex, tileResolution);
        sliceData.offsetX = offset.x;
        sliceData.offsetY = offset.y;
        sliceData.resolution = tileResolution;
        sliceData.uvScaleOffset = new Vector4((float)tileResolution / shadowmapWidth, (float)tileResolution / shadowmapHeight
                                            , (float)offset.x / shadowmapWidth, (float)offset.y / shadowmapHeight);

        ApplySliceTransform(ref sliceData, shadowmapWidth, shadowmapHeight);


        outSliceData = sliceData;

        return success;
    }

    /// <summary>
    /// 读取主光实际使用的 Depth / Normal Bias（尊重灯光 Custom Shadow Bias 与 URP Asset）。
    /// </summary>
    public static void GetMainLightBiasFactors(Light light, out float depthBias, out float normalBias)
    {
        depthBias = 0.05f;
        normalBias = 0.4f;

        if (light != null && light.TryGetComponent(out UniversalAdditionalLightData additionalLightData) && !additionalLightData.usePipelineSettings)
        {
            depthBias = light.shadowBias;
            normalBias = light.shadowNormalBias;
            return;
        }

        UniversalRenderPipelineAsset asset = UniversalRenderPipeline.asset;
        if (asset != null)
        {
            depthBias = asset.shadowDepthBias;
            normalBias = asset.shadowNormalBias;
        }
    }

    /// <summary>
    /// 光栅化 Depth Bias，对应 CommandBuffer.SetGlobalDepthBias，整帧只设一次即可。
    /// </summary>
    internal static void GetRasterizerDepthBias(PerObjectShadowSettings settings, Light light, out float bias, out float slopeBias)
    {
        if (settings != null && settings.biasSource == PerObjectShadowSettings.BiasSource.Custom)
        {
            bias = settings.customRasterizerDepthBias;
            slopeBias = settings.customRasterizerSlopeBias;
            return;
        }

        GetMainLightBiasFactors(light, out bias, out slopeBias);
    }

    /// <summary>
    /// Calculates the depth and normal bias used by ShadowCaster vertex shader (_ShadowBias).
    /// </summary>
    internal static Vector4 GetShadowBias(PerObjectShadowSettings settings, ref VisibleLight shadowLight, int shadowLightIndex, ref ShadowData shadowData, Matrix4x4 lightProjectionMatrix, float shadowResolution)
    {
        float depthBiasParam;
        float normalBiasParam;
        if (settings != null && settings.biasSource == PerObjectShadowSettings.BiasSource.Custom)
        {
            depthBiasParam = settings.customShaderDepthBias;
            normalBiasParam = settings.customShaderNormalBias;
        }
        else if (shadowLightIndex >= 0 && shadowLightIndex < shadowData.bias.Count)
        {
            depthBiasParam = shadowData.bias[shadowLightIndex].x;
            normalBiasParam = shadowData.bias[shadowLightIndex].y;
        }
        else
        {
            Debug.LogWarning(string.Format("{0} is not a valid light index.", shadowLightIndex));
            return Vector4.zero;
        }

        float frustumSize;
        if (shadowLight.lightType == LightType.Directional)
        {
            frustumSize = 2.0f / lightProjectionMatrix.m00;
        }
        else
        {
            Debug.LogWarning("Only directional shadow casters are supported in per object shadow");
            frustumSize = 0.0f;
        }

        float texelSize = frustumSize / shadowResolution;
        float depthBias = -depthBiasParam * texelSize;
        float normalBias = -normalBiasParam * texelSize;

        if (shadowData.supportsSoftShadows && shadowLight.light != null && shadowLight.light.shadows == LightShadows.Soft)
        {
            float kernelRadius = 2.5f;
            depthBias *= kernelRadius;
            normalBias *= kernelRadius;
        }

        return new Vector4(depthBias, normalBias, 0.0f, 0.0f);
    }

    /// <summary>
    /// Sets up the shadow bias, light direction and position for rendering.
    /// </summary>
    public static void SetupShadowCasterConstantBuffer(CommandBuffer cmd, ref VisibleLight shadowLight, Vector4 shadowBias)
    {
        cmd.SetGlobalVector("_ShadowBias", shadowBias);

        // Light direction is currently used in shadow caster pass to apply shadow normal offset (normal bias).
        Vector3 lightDirection = -shadowLight.localToWorldMatrix.GetColumn(2);
        cmd.SetGlobalVector("_LightDirection", new Vector4(lightDirection.x, lightDirection.y, lightDirection.z, 0.0f));

        // For punctual lights, computing light direction at each vertex position provides more consistent results (shadow shape does not change when "rotating the point light" for example)
        Vector3 lightPosition = shadowLight.localToWorldMatrix.GetColumn(3);
        cmd.SetGlobalVector("_LightPosition", new Vector4(lightPosition.x, lightPosition.y, lightPosition.z, 1.0f));
    }

    /// <summary>
    /// 配置一个角色阴影 Slice 的绘制状态
    /// </summary>
    public static void SetupPerObjectShadowSlice(CommandBuffer cmd, ref PerObjectShadowSliceData shadowSliceData, Matrix4x4 proj, Matrix4x4 view)
    {
        cmd.SetViewport(new Rect(shadowSliceData.offsetX, shadowSliceData.offsetY, shadowSliceData.resolution, shadowSliceData.resolution));
        cmd.SetViewProjectionMatrices(view, proj);
    }

    /// <summary>
    /// 录制一个角色全部 caster 的阴影绘制命令
    /// </summary>
    public static void RecordPerObjectShadowDrawCalls(PerObjectShadowData.ShadowCasterDrawCall[] drawCalls, CommandBuffer cmd)
    {
        if (drawCalls == null)
            return;

        for (int i = 0; i < drawCalls.Length; i++)
        {
            PerObjectShadowData.ShadowCasterDrawCall drawCall = drawCalls[i];
            if (drawCall.renderer == null || drawCall.material == null || drawCall.shadowCasterPass < 0)
                continue;

            cmd.DrawRenderer(drawCall.renderer, drawCall.material, drawCall.submeshIndex, drawCall.shadowCasterPass);
        }
    }

    /// <summary>
    /// 结束一个角色阴影 Slice 的绘制状态
    /// </summary>
    public static void CleanupPerObjectShadowSlice(CommandBuffer cmd)
    {
        cmd.DisableScissorRect();
    }


    /// <summary>
    /// Compute slice offset with fixed arrangements.
    /// </summary>
    /// <returns>sliceOffset position</returns>
    public static Vector2Int ComputeSliceOffset(int tileIndex, int tileResolution)
    {
        Vector2Int offset = Vector2Int.zero;

        int x = 0;
        for (; x < sliceArray.Length; x++)
        {
            if (tileIndex == sliceArray[x])
                break;
        }

        offset.x = x % 8 * tileResolution;
        offset.y = x / 8 * tileResolution;

        return offset;
    }

    /// <summary>
    /// Used for baking each tile transforms in each shadow matrix.
    /// </summary>
    /// <param name="shadowSliceData"></param>
    /// <param name="atlasWidth"></param>
    /// <param name="atlasHeight"></param>
    public static void ApplySliceTransform(ref PerObjectShadowSliceData shadowSliceData, int atlasWidth, int atlasHeight)
    {
        Matrix4x4 sliceTransform = Matrix4x4.identity;
        float oneOverAtlasWidth = 1.0f / atlasWidth;
        float oneOverAtlasHeight = 1.0f / atlasHeight;
        sliceTransform.m00 = shadowSliceData.resolution * oneOverAtlasWidth;
        sliceTransform.m11 = shadowSliceData.resolution * oneOverAtlasHeight;
        sliceTransform.m03 = shadowSliceData.offsetX * oneOverAtlasWidth;
        sliceTransform.m13 = shadowSliceData.offsetY * oneOverAtlasHeight;

        // Apply shadow slice scale and offset
        shadowSliceData.shadowTransform = sliceTransform * shadowSliceData.shadowTransform;
    }

    /// <summary>
    /// Chose Fixed Size Box Bounding.
    /// </summary>
    /// <param name="light"></param>
    /// <param name="boundsWS"></param>
    /// <returns></returns>
    [Obsolete("Use Culling Sphere")]
    public static bool ComputePerObjectShadowMatricesAndCullingBox(Light light, Bounds boundsWS, float farPlaneScale, int shadowResolution, out Matrix4x4 viewMatrix, out Matrix4x4 projMatrix)
    {
        Vector3 boxCenter = boundsWS.center;

        // Center to edge extend, lightViewSpace length equals to worldSpace length.
        float boxExtendLength = boundsWS.extents.magnitude;

        // Anti-Shimmering
        {
            float squrePixelWidth = 2 * boxExtendLength / shadowResolution;
            Vector3 sphereCenterLS = light.transform.worldToLocalMatrix.MultiplyPoint(boxCenter);
            sphereCenterLS.x /= squrePixelWidth;
            sphereCenterLS.x = Mathf.Floor(sphereCenterLS.x);
            sphereCenterLS.x *= squrePixelWidth;
            sphereCenterLS.y /= squrePixelWidth;
            sphereCenterLS.y = Mathf.Floor(sphereCenterLS.y);
            sphereCenterLS.y *= squrePixelWidth;
            boxCenter = light.transform.localToWorldMatrix.MultiplyPoint(sphereCenterLS);
        }

        Vector3 shadowMapEye = boxCenter - light.transform.forward * boxExtendLength;
        Vector3 shadowMapAt = boxCenter;
        var lookMatrix = Matrix4x4.LookAt(shadowMapEye, shadowMapAt, light.transform.up);
        // Matrix that mirrors along Z axis, to match the camera space convention.
        var scaleMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(1, 1, -1));
        // Final view matrix is inverse of the LookAt matrix, and then mirrored along Z.
        viewMatrix = scaleMatrix * lookMatrix.inverse;
        projMatrix = Matrix4x4.Ortho(-boxExtendLength, boxExtendLength, -boxExtendLength, boxExtendLength, 0.0f, 2.0f * boxExtendLength * farPlaneScale);

        return true;
    }

    /// <summary>
    /// ComputePerObjectShadowMatricesAndCullingBox
    /// </summary>
    /// <param name="light"></param>
    /// <param name="boundsWS"></param>
    /// <param name="viewMatrix"></param>
    /// <param name="projMatrix"></param>
    /// <returns></returns>
    [Obsolete("Use Culling Sphere")]
    public static bool ComputePerObjectShadowMatricesAndCullingBox(Light light, Bounds boundsWS, float farPlaneScale, out Matrix4x4 viewMatrix, out Matrix4x4 projMatrix, out Vector3[] cullingBoxVertex)
    {
        Vector3 boxCenter = boundsWS.center;

        // Center to edge extend, lightViewSpace length equals to worldSpace length.
        float boxExtendLength = boundsWS.extents.magnitude;

        Vector3 shadowMapEye = boxCenter - light.transform.forward * boxExtendLength;
        Vector3 shadowMapAt = boxCenter;
        var lookMatrix = Matrix4x4.LookAt(shadowMapEye, shadowMapAt, light.transform.up);
        // Matrix that mirrors along Z axis, to match the camera space convention.
        var scaleMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(1, 1, -1));
        // Final view matrix is inverse of the LookAt matrix, and then mirrored along Z.
        viewMatrix = scaleMatrix * lookMatrix.inverse;

        float zFar = 2.0f * boxExtendLength * farPlaneScale;
        projMatrix = Matrix4x4.Ortho(-boxExtendLength, boxExtendLength, -boxExtendLength, boxExtendLength, 0.0f, zFar);

        // Culling Box
        Vector3 axisX = light.transform.right;
        Vector3 axisY = light.transform.up;
        Vector3 cullingBoxNearTL = shadowMapEye - axisX * boxExtendLength + axisY * boxExtendLength;
        Vector3 cullingBoxNearTR = cullingBoxNearTL + 2 * axisX * boxExtendLength;
        Vector3 cullingBoxNearBL = cullingBoxNearTL - 2 * axisY * boxExtendLength;
        Vector3 cullingBoxNearBR = cullingBoxNearBL + 2 * axisX * boxExtendLength;
        Vector3 cullingBoxFarTL = cullingBoxNearTL + zFar * light.transform.forward;
        Vector3 cullingBoxFarTR = cullingBoxNearTR + zFar * light.transform.forward;
        Vector3 cullingBoxFarBL = cullingBoxNearBL + zFar * light.transform.forward;
        Vector3 cullingBoxFarBR = cullingBoxNearBR + zFar * light.transform.forward;

        Vector3[] cullingBox = new Vector3[8];
        cullingBox[0] = cullingBoxNearTL;
        cullingBox[1] = cullingBoxNearTR;
        cullingBox[2] = cullingBoxNearBL;
        cullingBox[3] = cullingBoxNearBR;
        cullingBox[4] = cullingBoxFarTL;
        cullingBox[5] = cullingBoxFarTR;
        cullingBox[6] = cullingBoxFarBL;
        cullingBox[7] = cullingBoxFarBR;

        cullingBoxVertex = cullingBox;

        return true;
    }

    /// <summary>
    /// Compute Culling Sphere.
    /// </summary>
    /// <returns></returns>
    public static bool ComputePerObjectShadowMatricesAndCullingSphere(Light light, Bounds boundsWS, float farPlaneScale, out Matrix4x4 viewMatrix, out Matrix4x4 projMatrix, out Vector3 sphereCenter, out float sphereRadius)
    {
        Vector3 boxCenter = boundsWS.center;

        // Center to edge extend, lightViewSpace length equals to worldSpace length.
        float boxExtendLength = boundsWS.extents.magnitude;

        Vector3 shadowMapEye = boxCenter - light.transform.forward * boxExtendLength;
        Vector3 shadowMapAt = boxCenter;
        var lookMatrix = Matrix4x4.LookAt(shadowMapEye, shadowMapAt, light.transform.up);
        // Matrix that mirrors along Z axis, to match the camera space convention.
        var scaleMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(1, 1, -1));
        // Final view matrix is inverse of the LookAt matrix, and then mirrored along Z.
        viewMatrix = scaleMatrix * lookMatrix.inverse;

        float zFar = 2.0f * boxExtendLength * farPlaneScale;
        projMatrix = Matrix4x4.Ortho(-boxExtendLength, boxExtendLength, -boxExtendLength, boxExtendLength, 0.0f, zFar);

        // Culling Sphere
        Vector3 axisX = light.transform.right;
        Vector3 axisY = light.transform.up;
        Vector3 cullingBoxNearTL = shadowMapEye - axisX * boxExtendLength + axisY * boxExtendLength;
        sphereCenter = shadowMapEye + zFar * 0.5f * light.transform.forward;
        sphereRadius = Vector3.Distance(cullingBoxNearTL, sphereCenter);

        return true;
    }

    /// <summary>
    /// 为每个物体算一个包住阴影视锥的球，用于相机视锥剔除
    /// </summary>
    public static void ComputePerObjectShadowCullingSphere(Light light, Bounds boundsWS, float farPlaneScale, out Vector3 sphereCenter, out float sphereRadius)
    {
        Vector3 boxCenter = boundsWS.center;

        // 中心到边缘延伸，光照视图空间长度等于世界空间长度
        float boxExtendLength = boundsWS.extents.magnitude;

        // ?
        Vector3 shadowMapEye = boxCenter - light.transform.forward * boxExtendLength;
        float zFar = 2.0f * boxExtendLength * farPlaneScale;

        // Culling Sphere
        Vector3 axisX = light.transform.right;
        Vector3 axisY = light.transform.up;
        Vector3 cullingBoxNearTL = shadowMapEye - axisX * boxExtendLength + axisY * boxExtendLength;

        sphereCenter = shadowMapEye + zFar * 0.5f * light.transform.forward;
        sphereRadius = Vector3.Distance(cullingBoxNearTL, sphereCenter);
    }


    /// <summary>
    /// 为每个物体构建阴影相机矩阵
    /// 选择了固定大小的框边界
    /// 这里没有级联，所以我们没有使用球体边界
    /// </summary>
    public static bool ComputePerObjectShadowMatrices(Light light, Bounds boundsWS, float farPlaneScale, int tileResolution, out Matrix4x4 viewMatrix, out Matrix4x4 projMatrix)
    {
        Vector3 boxCenter = boundsWS.center;

        // 中心到边缘延伸，光照视图空间长度等于世界空间长度
        float boxExtendLength = boundsWS.extents.magnitude;

        //// Object Shadow Center follow boxCenter, no need to Anti-Shimmering
        //{
        //    float squrePixelWidth = 2 * boxExtendLength / tileResolution;
        //    Vector3 sphereCenterLS = light.transform.worldToLocalMatrix.MultiplyPoint(boxCenter);
        //    sphereCenterLS.x /= squrePixelWidth;
        //    sphereCenterLS.x = Mathf.Floor(sphereCenterLS.x);
        //    sphereCenterLS.x *= squrePixelWidth;
        //    sphereCenterLS.y /= squrePixelWidth;
        //    sphereCenterLS.y = Mathf.Floor(sphereCenterLS.y);
        //    sphereCenterLS.y *= squrePixelWidth;
        //    boxCenter = light.transform.localToWorldMatrix.MultiplyPoint(sphereCenterLS);
        //}

        Vector3 shadowMapEye = boxCenter - light.transform.forward * boxExtendLength;
        Vector3 shadowMapAt = boxCenter;
        var lookMatrix = Matrix4x4.LookAt(shadowMapEye, shadowMapAt, light.transform.up);
        // Matrix that mirrors along Z axis, to match the camera space convention.
        var scaleMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(1, 1, -1));
        // Final view matrix is inverse of the LookAt matrix, and then mirrored along Z.
        viewMatrix = scaleMatrix * lookMatrix.inverse;

        float zFar = 2.0f * boxExtendLength * farPlaneScale;
        projMatrix = Matrix4x4.Ortho(-boxExtendLength, boxExtendLength, -boxExtendLength, boxExtendLength, 0.0f, zFar);

        return true;
    }

    /// <summary>
    ///使用相机截锥进行 boxCulling
    /// </summary>
    /// <param name="cullingBoxVertex"></param>
    /// <param name="camera"></param>
    /// <returns>true: IsNotCulling. false: culling</returns>
    public static bool ObjectShadowCameraFrustumBoxCulling(Vector3[] cullingBoxVertex, Camera camera)
    {
        Plane[] frustumPlanes = GeometryUtility.CalculateFrustumPlanes(camera);

        if (cullingBoxVertex.Length != 8 || frustumPlanes.Length != 6 || camera == null)
            return false;

        for (int i = 0; i < 6; i++)
        {
            Plane plane = frustumPlanes[i];
            for (int j = 0; j < 8; j++)
            {
                Vector3 point = cullingBoxVertex[j];

                float d = Vector3.Dot(point, plane.normal);

                // Inside, check next plane
                if (plane.distance + d > 0)
                    break;

                // All vertices are outside this plane
                if (j == 7)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// 使用相机截锥进行球体剔除
    /// </summary>
    /// <returns>true: 被剔除</returns>
    public static bool ObjectShadowCameraFrustumSphereCulling(Plane[] frustumPlanes, Vector3 sphereCenter, float sphereRadius)
    {
        if (sphereCenter == null || sphereRadius == 0)
            return true;

        for (int i = 0; i < 6; i++)
        {
            Plane plane = frustumPlanes[i];
            float d = Vector3.Dot(sphereCenter, plane.normal);

            if (plane.distance + d + sphereRadius < 0)
                return true;
        }

        return false;
    }

    /// <summary>
    /// 从 ShadowUtils 复制。对投影矩阵应用z反转
    /// </summary>
    /// <returns>ShadowTransform VP</returns>
    static Matrix4x4 GetShadowTransform(Matrix4x4 proj, Matrix4x4 view)
    {
        // 手动对投影矩阵应用 z 反转
        if (SystemInfo.usesReversedZBuffer)
        {
            proj.m20 = -proj.m20;
            proj.m21 = -proj.m21;
            proj.m22 = -proj.m22;
            proj.m23 = -proj.m23;
        }

        Matrix4x4 worldToShadow = proj * view;

        var textureScaleAndBias = Matrix4x4.identity;
        textureScaleAndBias.m00 = 0.5f;
        textureScaleAndBias.m11 = 0.5f;
        textureScaleAndBias.m22 = 0.5f;
        textureScaleAndBias.m03 = 0.5f;
        textureScaleAndBias.m23 = 0.5f;
        textureScaleAndBias.m13 = 0.5f;
        // textureScaleAndBias maps texture space coordinates from [-1,1] to [0,1]

        // Apply texture scale and offset to save a MAD in shader.
        return textureScaleAndBias * worldToShadow;
    }

    public static Matrix4x4 GetShadowProjectorToWorldMatrix(Matrix4x4 proj, Matrix4x4 view)
    {
        Matrix4x4 worldToShadow = proj * view;
        Matrix4x4 shadowToworld = worldToShadow.inverse;

        return shadowToworld;
    }

    /// <summary>
    /// Use URP ShadowUtils.
    /// </summary>
    /// <param name="handle">RTHandle to check (can be null).</param>
    /// <param name="width">Width of the Shadow Map.</param>
    /// <param name="height">Height of the Shadow Map.</param>
    /// <param name="bits">Minimum depth bits of the Shadow Map.</param>
    /// <param name="anisoLevel">Anisotropic filtering level of the Shadow Map.</param>
    /// <param name="mipMapBias">Bias applied to mipmaps during filtering of the Shadow Map.</param>
    /// <param name="name">Name of the Shadow Map.</param>
    /// <returns>If the RTHandle was re-allocated</returns>
    public static bool ShadowRTReAllocateIfNeeded(ref RTHandle handle, int width, int height, int bits, int anisoLevel = 1, float mipMapBias = 0, string name = "")
    {
        return ShadowUtils.ShadowRTReAllocateIfNeeded(ref handle, width, height, bits, anisoLevel, mipMapBias, name);
    }
}
