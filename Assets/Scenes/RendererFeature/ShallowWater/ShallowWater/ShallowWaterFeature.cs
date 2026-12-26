using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static Unity.Burst.Intrinsics.X86.Avx;


public class ShallowWaterFeature : ScriptableRendererFeature
{
    [System.Serializable]
    public class Settings
    {
        public RenderPassEvent renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;

        [Header("基础设置")]
        public Shader RenderDepthShader;
        public ComputeShader ShallowWaterComputeShader;

        [Header("开关")]
        public bool NormalEnable = true;
        public bool HightEnable = false;

        [Header("精度设置")]
        [Range(128, 512)]
        public int HeightMapSize = 256;

        [Header("交互效果")]
        [Range(0, 0.99f)]
        public float Damping = 0.98f;
        [Range(0, 0.49f)]
        public float TravelSpeed = 0.45f;
        [Range(0, 5)]
        public float ShallowWaterMaxDepth = 1;

        [Header("绘制方式")]
        public bool UseCircleShape = false; // 开关：是否使用圆形代替深度
        [Range(0.1f, 5f)]
        public float CircleRadius = 0.5f;   // 圆形半径
    }

    public Settings settings = new Settings();
    ShallowWaterPass m_ShallowWaterPass;

    public override void Create()
    {
        if (!SystemInfo.supportsComputeShaders)
        {
            //Debug.LogError("System does not support Compute Shaders");
            this.SetActive(false);
            return;
        }
        m_ShallowWaterPass = new ShallowWaterPass(settings);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (m_ShallowWaterPass == null || settings.RenderDepthShader == null || settings.ShallowWaterComputeShader == null)
            return;

        if (ShallowWater.Instance == null ||!ShallowWater.Instance.IsDeviceSupports )
            return;

        renderer.EnqueuePass(m_ShallowWaterPass);
    }

    protected void OnDisable()
    {
        m_ShallowWaterPass?.Cleanup();
        m_ShallowWaterPass = null;
    }

    protected override void Dispose(bool disposing)
    {
        m_ShallowWaterPass?.Cleanup();
        m_ShallowWaterPass = null;
    }
}


class ShallowWaterPass : ScriptableRenderPass
{
    private const string k_ProfilerTag = "Shallow Water Simulation";

    private ShallowWater data => ShallowWater.Instance;
    private Shader renderDepthShader;
    private ComputeShader cs;
    private int kernelMain;
    private int kernelUpdate;

    // 逻辑状态
    private bool normalEnable;
    private bool hightEnable;
    private bool m_IsInitialized = false;
    private bool useCircleShape;
    private float circleRadius;

    // 关键字
    private LocalKeyword m_KeywordNormal;           // 使用片元着色法线
    private LocalKeyword m_KeywordHight;            // 使用顶点着色高度变化
    private LocalKeyword m_KeywordObjDepthMode;     // 开启使用物体深度，关闭使用实心圆模拟深度
    public static readonly string k_ShallowWaterNormal = "_ENABLE_SHALLOWWATER_NORMAL";
    public static readonly string k_ShallowWaterHeight = "_ENABLE_SHALLOWWATER_HEIGHT";
    public static readonly string k_ShallowWaterDephtM = "_ENABLE_SHALLOWWATER_DEPTHMODE";

    // 运行时资源
    private RenderTexture m_ShallowObjDepthRT;              // 物体深度
    private RenderTexture m_ShallowCameraDepthBuffer;       // 深度缓冲区 (Z-Buffer) 确定物体深度渲染顺序
    private RenderTexture m_ShallowWaterHeightRT;           // 输出高度值
    private RenderTexture m_ShallowWaterNormalRT;           // 输出法线 (R16G16)
    private Material m_DepthMaterial;
    // RTHandle
    private RTHandle m_ObjDepthHandle;
    private RTHandle m_ShallowCameraDepthHandle;

    // Compute Shader Buffers
    private Queue<ComputeBuffer> bufferQueue = new Queue<ComputeBuffer>();
    private Queue<ComputeBuffer> backupBufferQueue = new Queue<ComputeBuffer>();

    // 位置更新数据
    private Vector3 targetPos;              // 物体位置
    private bool shallowCameraMoved;        // 模拟相机位置是否移动
    private Vector3 curCameraPos;           // 当前模拟中心位置
    private Vector2 cameraMoveXZ;           // 这一帧的移动向量
    private Vector2 lastCoreCameraPosXZ;    // 主相机 上一次水平位置
    private Vector2 coreCameraPosXZ;        // 主相机 当前帧水平位置
    private bool isFirstFrame = true;       // 标记第一帧

    // 相机数据
    private float orthoSize;
    private int farClipPlane;
    private float oldOrthoSize = 0;

    // 计算参数
    private int heightMapSize;
    private float damping;
    private float travelSpeed;
    private float shallowWaterMaxDepth;

    // 正交相机渲染深度矩阵
    private Matrix4x4 projMatrix;
    private Matrix4x4 viewMatrix;

    private static int s_ShallowWaterNormalRT = Shader.PropertyToID("_ShallowWaterNormalRT");
    private static int s_ShallowWaterHeightRT = Shader.PropertyToID("_ShallowWaterHeightRT");
    private static int s_ShallowObjDepthRT = Shader.PropertyToID("_ShallowObjDepthRT");
    private static int s_ShallowWaterSize = Shader.PropertyToID("_ShallowWaterSize");
    private static int s_TargetPosWS = Shader.PropertyToID("_TargetPosWS");
    private static int s_SWMatParamses = Shader.PropertyToID("_SWMatParamse");
    private static int s_SWSimulateParams = Shader.PropertyToID("_SWSimulateParams");
    private static int s_SWCamParams = Shader.PropertyToID("_SWCamParams");
    private static int s_heightMapSize = Shader.PropertyToID("_heightMapSize");
    private static int s_CurrentBuffer = Shader.PropertyToID("CurrentBuffer");
    private static int s_PrevBuffer = Shader.PropertyToID("PrevBuffer");
    private static int s_PrevPrevBuffer = Shader.PropertyToID("PrevPrevBuffer");
    private static int s_NewCurrentBuffer = Shader.PropertyToID("NewCurrentBuffer");
    private static int s_NewPrevBuffer = Shader.PropertyToID("NewPrevBuffer");
    private static int s_NewPrevPrevBuffer = Shader.PropertyToID("NewPrevPrevBuffer");

    public ShallowWaterPass(ShallowWaterFeature.Settings settings)
    {
        this.renderPassEvent = settings.renderPassEvent;
        renderDepthShader = settings.RenderDepthShader;
        cs = settings.ShallowWaterComputeShader;
        hightEnable = settings.HightEnable;
        normalEnable = settings.NormalEnable;
        heightMapSize =  settings.HeightMapSize;
        damping = settings.Damping;
        travelSpeed = settings.TravelSpeed;
        shallowWaterMaxDepth = settings.ShallowWaterMaxDepth;
        useCircleShape = settings.UseCircleShape;
        circleRadius = settings.CircleRadius;
    }

    public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
    {
        if (data == null || !data.IsRenderActive)
        {
            return;
        }
         
        if (!m_IsInitialized)
            ReceiveShallowWaterData();

        if (oldOrthoSize != orthoSize)
        {
            oldOrthoSize = orthoSize;
            // 构建投影矩阵（仅一次）
            projMatrix = Matrix4x4.Ortho(-orthoSize, orthoSize, -orthoSize, orthoSize, 0.3f, farClipPlane);
            projMatrix = GL.GetGPUProjectionMatrix(projMatrix, true);
        }

        UpdateCurCameraTrans();

        CheckResources();

        SetGlobalShaderVariables(cmd);

        //告诉管线当前 Pass 会向这两个 RT 写入数据
        if (m_ShallowObjDepthRT != null && m_ShallowCameraDepthBuffer != null)
        {
            ConfigureTarget(m_ObjDepthHandle, m_ShallowCameraDepthHandle);
            ConfigureClear(ClearFlag.None, Color.black);
        }
    }

    public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
    {
        CommandBuffer cmd = CommandBufferPool.Get(k_ProfilerTag);

        if (data == null || !m_IsInitialized || !data.IsRenderActive)
        {
            CoreUtils.SetKeyword(cmd, k_ShallowWaterNormal, false);
            CoreUtils.SetKeyword(cmd, k_ShallowWaterHeight, false);
            //Cleanup();
            return;
        }

        Camera mainCam = renderingData.cameraData.camera;

        RenderInteractionDepth(cmd);

        DispatchSimulation(cmd, shallowCameraMoved);

        context.ExecuteCommandBuffer(cmd);

        cmd.Clear(); // 必须立刻清理，避免命令重复

        // 重置相机状态：SetupCameraProperties 会自动重置 View、Projection 矩阵以及相关的 Shader 变量
        // 这比手动 SetViewProjectionMatrices 要安全得多
        context.SetupCameraProperties(mainCam);

        // 还原 Render Target
        // 注意：在较新版本的 URP 中，cameraColorTargetHandle 可能已弃用，
        // 若遇到兼容性问题，可尝试删除这两行还原代码，通常 URP 会自动处理后续 Pass 的 RT。
        var cameraTargetHandle = renderingData.cameraData.renderer.cameraColorTargetHandle;
        var cameraDepthHandle = renderingData.cameraData.renderer.cameraDepthTargetHandle;
        if (cameraTargetHandle != null && cameraDepthHandle != null)
            cmd.SetRenderTarget(cameraTargetHandle, cameraDepthHandle);

        context.ExecuteCommandBuffer(cmd);

        CommandBufferPool.Release(cmd);
    }

    public override void OnCameraCleanup(CommandBuffer cmd)
    {
        base.OnCameraCleanup(cmd);
        CoreUtils.SetKeyword(cmd, k_ShallowWaterNormal, false);
        CoreUtils.SetKeyword(cmd, k_ShallowWaterHeight, false);
    }


    /// <summary>
    /// 更新ShallowWater数据
    /// </summary>
    private void ReceiveShallowWaterData()
    {
        farClipPlane = data.FarClipPlane;
        orthoSize = data.OrthographicSize;
    }

    /// <summary>
    /// 更新模拟中心位置
    /// </summary>
    private void UpdateCurCameraTrans()
    {
        shallowCameraMoved = false;
        targetPos = data.InteractionTarget.transform.position;
        float moveUnit = orthoSize * 2f / heightMapSize;
        targetPos.x = Mathf.FloorToInt(targetPos.x / moveUnit) * moveUnit;
        targetPos.z = Mathf.FloorToInt(targetPos.z / moveUnit) * moveUnit;

        coreCameraPosXZ.Set(targetPos.x, targetPos.z);
        cameraMoveXZ = Vector2.zero;

        if (isFirstFrame)
        {
            curCameraPos.Set(targetPos.x, targetPos.y + 0.5f, targetPos.z);
            lastCoreCameraPosXZ = coreCameraPosXZ;
            isFirstFrame = false;
            return;
        }

        Vector2 distanceXZ = coreCameraPosXZ - lastCoreCameraPosXZ;
        float distance = distanceXZ.x * distanceXZ.x + distanceXZ.y * distanceXZ.y;

        if (distance >= data.Distance2Render * data.Distance2Render)
        {
            shallowCameraMoved = true;
            cameraMoveXZ = distanceXZ;
            curCameraPos.Set(targetPos.x, targetPos.y + 0.5f, targetPos.z);
            lastCoreCameraPosXZ = coreCameraPosXZ;
        }
    }

    /// <summary>
    /// 初始化资源
    /// </summary>
    private void CheckResources()
    {
        int size = heightMapSize;
        int depthsize = heightMapSize;

        bool needRebuild = false;
        if (m_ShallowObjDepthRT == null || m_ShallowObjDepthRT.width != size)
            needRebuild = true;
        if (normalEnable && (m_ShallowWaterNormalRT == null || m_ShallowWaterNormalRT.width != size)) 
            needRebuild = true;
        if (hightEnable && (m_ShallowWaterHeightRT == null || m_ShallowWaterHeightRT.width != size))
            needRebuild = true;
        if (!needRebuild) 
            return;

        kernelMain = cs.FindKernel("CSMain");
        kernelUpdate = cs.FindKernel("UpdateBufferCS");

        Cleanup(); // 大小改变或资源丢失时清理旧资源

        m_ShallowObjDepthRT = new RenderTexture(depthsize, depthsize, 0, RenderTextureFormat.R8);
        m_ShallowObjDepthRT.name = "ShallowWater_ObjDepth";
        m_ShallowCameraDepthBuffer = new RenderTexture(depthsize, depthsize, 16, RenderTextureFormat.Depth);
        m_ShallowCameraDepthBuffer.name = "ShallowWater_DepthBuffer";
        m_ObjDepthHandle = RTHandles.Alloc(m_ShallowObjDepthRT);
        m_ShallowCameraDepthHandle = RTHandles.Alloc(m_ShallowCameraDepthBuffer);

        m_KeywordHight = new LocalKeyword(cs, "_ENABLE_SHALLOWWATER_HEIGHT");
        m_KeywordNormal = new LocalKeyword(cs, "_ENABLE_SHALLOWWATER_NORMAL");
        m_KeywordObjDepthMode = new LocalKeyword(cs, "_ENABLE_SHALLOWWATER_DEPTHMODE");

        // 创建 RT
        if (normalEnable)
        {
            m_ShallowWaterNormalRT = new RenderTexture(size, size, 0, UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_SFloat);
            m_ShallowWaterNormalRT.enableRandomWrite = true;
            m_ShallowWaterNormalRT.name = "ShallowWater_NormalRT";
            m_ShallowWaterNormalRT.Create();
        }

        if (hightEnable)
        {
            m_ShallowWaterHeightRT = new RenderTexture(size, size, 0, UnityEngine.Experimental.Rendering.GraphicsFormat.R16_SFloat);
            m_ShallowWaterHeightRT.enableRandomWrite = true;
            m_ShallowWaterHeightRT.name = "ShallowWater_HeightMap";
            m_ShallowWaterHeightRT.Create();
        }

        // 创建 Material
        m_DepthMaterial = new Material(renderDepthShader);

        // 创建 Buffers
        int count = size * size;
        int stride = Marshal.SizeOf<float>();

        // 清空队列
        bufferQueue.Clear();
        backupBufferQueue.Clear();

        // 创建 6 个 Buffer (3个主用，3个备用)
        bufferQueue.Enqueue(new ComputeBuffer(count, stride));
        bufferQueue.Enqueue(new ComputeBuffer(count, stride));
        bufferQueue.Enqueue(new ComputeBuffer(count, stride));

        backupBufferQueue.Enqueue(new ComputeBuffer(count, stride));
        backupBufferQueue.Enqueue(new ComputeBuffer(count, stride));
        backupBufferQueue.Enqueue(new ComputeBuffer(count, stride));

        // 遍历所有 Buffer 进行初始化清零
        float[] clearData = new float[count];
        foreach (var buffer in bufferQueue)
        {
            buffer.SetData(clearData);
        }
        foreach (var buffer in backupBufferQueue)
        {
            buffer.SetData(clearData);
        }

        m_IsInitialized = true;
    }

    /// <summary>
    /// 渲染物体深度 (Interaction)
    /// </summary>
    private void RenderInteractionDepth(CommandBuffer cmd)
    {
        if (useCircleShape)
            return;

        //if (shallowCameraMoved)
        //{
            // 直接从 Camera 组件获取矩阵
            //viewMatrix = data.curCamera.worldToCameraMatrix;
            //projMatrix = data.curCamera.projectionMatrix;

            // 手动构建矩阵
            // 视图矩阵（时时）
            Quaternion viewRotation = Quaternion.Euler(90, 0, 0);
            viewMatrix = Matrix4x4.TRS(curCameraPos, viewRotation, new Vector3(1, 1, -1)).inverse;
        //}

        cmd.SetRenderTarget(m_ShallowObjDepthRT, m_ShallowCameraDepthBuffer.depthBuffer);
        cmd.ClearRenderTarget(true, true, Color.black);
        cmd.SetViewProjectionMatrices(viewMatrix, projMatrix);

        // 只绘制单一目标
        cmd.DrawRenderer(data.InteractionTarget, m_DepthMaterial);
    }

    /// <summary>
    /// 执行物理模拟 (Compute Shader)
    /// </summary>
    private void DispatchSimulation(CommandBuffer cmd, bool centerMoved)
    {
        if (bufferQueue.Count < 3 || backupBufferQueue.Count < 3) return;

        // 顺序：Current -> Prev -> PrevPrev
        var current = bufferQueue.Dequeue();
        var pre = bufferQueue.Dequeue();
        var prepre = bufferQueue.Dequeue();

        cmd.SetComputeIntParam(cs, s_heightMapSize, heightMapSize);

        Vector4 simulateParams = new Vector4( 0, 0, damping, travelSpeed);

        // 如果中心移动了，执行数据搬运 (无限水面逻辑)
        if (centerMoved && cameraMoveXZ != Vector2.zero)
        {
            simulateParams.x = cameraMoveXZ.x / (orthoSize * 2);
            simulateParams.y = cameraMoveXZ.y / (orthoSize * 2);
            cmd.SetComputeVectorParam(cs, s_SWSimulateParams, simulateParams);

            // 绑定旧数据 (Read)
            cmd.SetComputeBufferParam(cs, kernelUpdate, s_CurrentBuffer, current);
            cmd.SetComputeBufferParam(cs, kernelUpdate, s_PrevBuffer, pre);
            cmd.SetComputeBufferParam(cs, kernelUpdate, s_PrevPrevBuffer, prepre);

            // 将旧 Buffer 扔进备用队列 (回收)
            backupBufferQueue.Enqueue(current);
            backupBufferQueue.Enqueue(pre);
            backupBufferQueue.Enqueue(prepre);

            // 从备用队列拿出新 Buffer (Write)
            current = backupBufferQueue.Dequeue();
            pre = backupBufferQueue.Dequeue();
            prepre = backupBufferQueue.Dequeue();

            // 4. 绑定新数据 (作为写入目标)
            cmd.SetComputeBufferParam(cs, kernelUpdate, s_NewCurrentBuffer, current);
            cmd.SetComputeBufferParam(cs, kernelUpdate, s_NewPrevBuffer, pre);
            cmd.SetComputeBufferParam(cs, kernelUpdate, s_NewPrevPrevBuffer, prepre);

            Dispatch(cmd, cs, kernelUpdate, heightMapSize);
        }

        // 核心逻辑：复刻 Enqueue 顺序 (轮转)
        bufferQueue.Enqueue(prepre);
        bufferQueue.Enqueue(current);
        bufferQueue.Enqueue(pre);

        // 波浪模拟
        cmd.SetComputeVectorParam(cs, s_SWCamParams, new Vector4(farClipPlane, -shallowWaterMaxDepth, 0, 1.0f / orthoSize));
        cmd.SetComputeVectorParam(cs, s_SWSimulateParams, simulateParams);

        // 绑定 RT
        if (useCircleShape)
        {
            cmd.SetKeyword(cs, m_KeywordObjDepthMode, true);
            if (data.InteractionTarget != null)
            {
                // 相对坐标 = 物体世界坐标 - 模拟相机中心坐标
                Vector2 interactionLocalPos = new Vector2(targetPos.x - curCameraPos.x, targetPos.z - curCameraPos.z);
                cmd.SetComputeVectorParam(cs, "_InteractionLocalPos", interactionLocalPos);
                cmd.SetComputeFloatParam(cs, "_InteractionRadius", circleRadius);
            }
        }
        else
        {
            cmd.SetKeyword(cs, m_KeywordObjDepthMode, false);
            //cs.DisableKeyword("_ENABLE_SHALLOWWATER_DEPTHMODE");
            cmd.SetComputeTextureParam(cs, kernelMain, s_ShallowObjDepthRT, m_ShallowObjDepthRT);
        }

        if (normalEnable)
        {
            cmd.SetKeyword(cs, m_KeywordNormal, true);
            cmd.SetComputeTextureParam(cs, kernelMain, s_ShallowWaterNormalRT, m_ShallowWaterNormalRT);
        }
        else
            cmd.SetKeyword(cs, m_KeywordNormal, false);

        if (hightEnable)
        {
            cmd.SetKeyword(cs, m_KeywordHight, true);
            cmd.SetComputeTextureParam(cs, kernelMain, s_ShallowWaterHeightRT, m_ShallowWaterHeightRT);
        }
        else
            cmd.SetKeyword(cs, m_KeywordHight, false);

        // 绑定 Buffer (注意：这里 current 是本次计算的写入目标)
        cmd.SetComputeBufferParam(cs, kernelMain, s_CurrentBuffer, current);
        cmd.SetComputeBufferParam(cs, kernelMain, s_PrevBuffer, pre);
        cmd.SetComputeBufferParam(cs, kernelMain, s_PrevPrevBuffer, prepre);

        Dispatch(cmd, cs, kernelMain, heightMapSize);
    }

    /// <summary>
    /// 设置全局 Shader 变量供水面 Shader 使用
    /// </summary>
    private void SetGlobalShaderVariables(CommandBuffer cmd)
    {
        if (normalEnable)
        {
            CoreUtils.SetKeyword(cmd, k_ShallowWaterNormal, true);
            cmd.SetGlobalTexture(s_ShallowWaterNormalRT, m_ShallowWaterNormalRT);
        }
        else
            CoreUtils.SetKeyword(cmd, k_ShallowWaterNormal, false);

        if (hightEnable)
        {
            CoreUtils.SetKeyword(cmd, k_ShallowWaterHeight, true);
            cmd.SetGlobalTexture(s_ShallowWaterHeightRT, m_ShallowWaterHeightRT);
        }
        else
            CoreUtils.SetKeyword(cmd, k_ShallowWaterHeight, false);

        cmd.SetGlobalFloat(s_ShallowWaterSize, heightMapSize);
        if (useCircleShape)
            cmd.SetGlobalVector(s_TargetPosWS, targetPos);

        // 传入位置信息，用于水面Shader做UV偏移对齐
        cmd.SetGlobalVector(s_SWMatParamses, new Vector4(curCameraPos.x, curCameraPos.z, farClipPlane, 1.0f / (orthoSize * 2)));
    }

    private void Dispatch(CommandBuffer cmd, ComputeShader cs, int kernel, int size)
    {
        int threadGroups = Mathf.CeilToInt(size / 8f);
        cmd.DispatchCompute(cs, kernel, threadGroups, threadGroups, 1);
    }

    public void Cleanup()
    {
        CoreUtils.Destroy(m_ShallowCameraDepthBuffer);
        CoreUtils.Destroy(m_ShallowObjDepthRT);
        CoreUtils.Destroy(m_ShallowWaterHeightRT);
        CoreUtils.Destroy(m_ShallowWaterNormalRT);
        CoreUtils.Destroy(m_DepthMaterial);

        if (m_ObjDepthHandle != null) m_ObjDepthHandle.Release();
        if (m_ShallowCameraDepthHandle != null) m_ShallowCameraDepthHandle.Release();

        // 销毁队列里的 Buffer
        if (bufferQueue != null)
        {
            foreach (var b in bufferQueue) b?.Release();
            bufferQueue.Clear();
        }
        if (backupBufferQueue != null)
        {
            foreach (var b in backupBufferQueue) b?.Release();
            backupBufferQueue.Clear();
        }
        m_IsInitialized = false;
        isFirstFrame = true;
    }
}
