using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Experimental.Rendering.RenderGraphModule;

internal class PerObjectScreenSpaceShadowsPass : ScriptableRenderPass
{
    private static class PerObjectShadowProjectorConstant
    {
        public static int _PerObjectWorldToShadow;
        public static int _PerObjectUVScaleOffset;
        public static int _PerObjectShadowParams;
        public static int _PerObjectShadowScaledScreenParams;
    }
    // Profiling tag
    private static string m_ProfilerTag = "PerObjectScreenSpaceShadows";
    private static ProfilingSampler m_ProfilingSampler = new ProfilingSampler(m_ProfilerTag);

    // Public Variables

    // Private Variables
    private PerObjectShadowSettings m_CurrentSettings;
    private RTHandle m_ScreenSpaceShadowTexture;
    private Material m_Material;
    private List<PerObjectShadowData> m_ObjectsShadowDataList;
    private int m_ValidObjectsNum;

    // Constants


    // Statics

    internal PerObjectScreenSpaceShadowsPass()
    {
        PerObjectShadowProjectorConstant._PerObjectWorldToShadow = Shader.PropertyToID("_PerObjectWorldToShadow");
        PerObjectShadowProjectorConstant._PerObjectUVScaleOffset = Shader.PropertyToID("_PerObjectUVScaleOffset");
        PerObjectShadowProjectorConstant._PerObjectShadowParams = Shader.PropertyToID("_PerObjectShadowParams");
        PerObjectShadowProjectorConstant._PerObjectShadowScaledScreenParams = Shader.PropertyToID("_PerObjectShadowScaledScreenParams");
    }

    /// <summary>
    /// Cleans up resources used by the pass.
    /// </summary>
    public void Dispose()
    {
        m_ScreenSpaceShadowTexture?.Release();
    }

    internal bool Setup(PerObjectShadowSettings settings, Material material, ref List<PerObjectShadowData> objectsShadowDataList, int validObjectsNum)
    {
        m_CurrentSettings = settings;
        m_Material = material;
        m_ObjectsShadowDataList = objectsShadowDataList;
        m_ValidObjectsNum = validObjectsNum;
        ConfigureInput(ScriptableRenderPassInput.Depth);

        return m_Material != null && m_ValidObjectsNum > 0;
    }

    /// <inheritdoc/>
    public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
    {
        var desc = renderingData.cameraData.cameraTargetDescriptor;
        desc.depthBufferBits = 0;
        desc.msaaSamples = 1;
        desc.graphicsFormat = GraphicsFormat.R8_UNorm;

        RenderingUtils.ReAllocateIfNeeded(ref m_ScreenSpaceShadowTexture, desc, FilterMode.Point, TextureWrapMode.Clamp, name: "_PerObjectScreenSpaceShadowmapTexture");
        cmd.SetGlobalTexture(m_ScreenSpaceShadowTexture.name, m_ScreenSpaceShadowTexture.nameID);

        ConfigureTarget(m_ScreenSpaceShadowTexture);
        ConfigureClear(ClearFlag.Color, Color.white);
    }


    public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
    {
        var cmd = CommandBufferPool.Get(m_ProfilerTag);

        using (new ProfilingScope(cmd, m_ProfilingSampler))
        {
            // 原始
            //RenderingUtils.SetScaleBiasRt(cmd, in renderingData);
            //var softShadowQuality = (m_CurrentSettings.softShadowQuality == SoftShadowQuality.UsePipelineSettings)
            //    ? UniversalRenderPipeline.asset?.softShadowQuality : m_CurrentSettings.softShadowQuality;

            SoftShadowQuality softShadowQuality = m_CurrentSettings.softShadowQuality;

            cmd.SetGlobalFloat(PerObjectShadowProjectorConstant._PerObjectShadowParams, (float)softShadowQuality);

            Vector2 rtSize = new Vector2(m_ScreenSpaceShadowTexture.rt.width, m_ScreenSpaceShadowTexture.rt.height);
            ExecuteDrawPerObjectShadowProjector(cmd, rtSize, m_Material, 0, m_ObjectsShadowDataList, m_ValidObjectsNum);
        }

        // 执行并释放 CommandBuffer
        context.ExecuteCommandBuffer(cmd);
        CommandBufferPool.Release(cmd);
    }


    public static void ExecuteDrawPerObjectShadowProjector(CommandBuffer cmd, Vector2 rtSize, Material material, int shaderPass, List<PerObjectShadowData> objectsShadowDataList, int validObjectsNum)
    {
        Vector4 scaledScreenParams = new Vector4(rtSize.x, rtSize.y, 1.0f / rtSize.x, 1.0f / rtSize.y);
        material.SetVector(PerObjectShadowProjectorConstant._PerObjectShadowScaledScreenParams, scaledScreenParams);

        Matrix4x4[] shadowProjectorToWorldMatrixArray = new Matrix4x4[validObjectsNum];
        Matrix4x4[] perObjectWorldToShadowMatrixArray = new Matrix4x4[validObjectsNum];
        Vector4[] perObjectUVScaleOffsetArray = new Vector4[validObjectsNum];
        int validObjectIndex = 0;
        foreach (var objShadowData in objectsShadowDataList)
        {
            if (objShadowData != null && objShadowData.IsDataValid() && !objShadowData.IsCulled())
            {
                shadowProjectorToWorldMatrixArray[validObjectIndex] = objShadowData.sliceData.shadowToWorldMatrix;
                perObjectWorldToShadowMatrixArray[validObjectIndex] = objShadowData.sliceData.shadowTransform;
                perObjectUVScaleOffsetArray[validObjectIndex] = objShadowData.sliceData.uvScaleOffset;

                validObjectIndex++;
            }
        }

        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetMatrixArray(PerObjectShadowProjectorConstant._PerObjectWorldToShadow, perObjectWorldToShadowMatrixArray);
        block.SetVectorArray(PerObjectShadowProjectorConstant._PerObjectUVScaleOffset, perObjectUVScaleOffsetArray);

        cmd.DrawMeshInstanced(PerObjectShadowUtils.shadowProjectorMesh, 0, material, shaderPass, shadowProjectorToWorldMatrixArray, validObjectsNum, block);


    }
}

