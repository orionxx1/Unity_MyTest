using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GpuDrivenCore
{
    public class HizRenderFeature : ScriptableRendererFeature
    {
        [System.Serializable]
        public class Settings
        {
            [Header("Hiz")] public bool enableHiz = false;
            public RenderPassEvent renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
            public ComputeShader hizShader;

            public bool IsEnableHiz()
            {
                UniversalRenderPipelineAsset pipe = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

                return enableHiz && SystemInfo.supportsComputeShaders && pipe.supportsCameraDepthTexture && hizShader != null;
            }
        }

        [SerializeField] public Settings m_Settings = new Settings();
        public static bool enableHiz;
        HizPass m_HizPass;
        
        public override void Create()
        {
            enableHiz = m_Settings.IsEnableHiz();
            if (enableHiz)
            {
                m_HizPass = new HizPass();
                m_HizPass.hizShader = m_Settings.hizShader;
                m_HizPass.renderPassEvent = m_Settings.renderPassEvent;
            }
        }

        // 增加清理逻辑，防止内存泄漏
        protected override void Dispose(bool disposing)
        {
            if (m_HizPass != null)
            {
                m_HizPass.Cleanup();
            }
            base.Dispose(disposing);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!SystemInfo.supportsComputeShaders)
                return;

            var cameraData = renderingData.cameraData;
            
            if (m_Settings.IsEnableHiz() && !cameraData.isSceneViewCamera && !cameraData.isPreviewCamera && cameraData.camera == Camera.main)
            {
                //Hiz针对主相机有效
                renderer.EnqueuePass(m_HizPass);
            }
        }
    }

    public class HizPass : ScriptableRenderPass
    {
        private static int s_HizMap = Shader.PropertyToID("_HizMap");
        private static int s_HizCameraMatrixVP = Shader.PropertyToID("_HizCameraMatrixVP");
        private static int s_HizMapSize = Shader.PropertyToID("_HizMapSize");
        private static int s_SourceTex = Shader.PropertyToID("_SourceTex");

        public static RenderTexture HizMap;
        public ComputeShader hizShader;
        private static Matrix4x4 HizCameraMatrixVP;

        private static int[] s_TexMaps = new int[4]
        {
                Shader.PropertyToID("_TexMip0"),
                Shader.PropertyToID("_TexMip1"),
                Shader.PropertyToID("_TexMip2"),
                Shader.PropertyToID("_TexMip3"),
        };

        private const int C_HizMapSize = 128;   // HizMap高度 固定这个大小 勿改
        private const int C_HizMapMipBias = 0;

        public HizPass()
        {
            if (hizShader != null)
            {
                if (SystemInfo.usesReversedZBuffer)
                    hizShader.EnableKeyword("_REVERSE_Z");
                else
                    hizShader.DisableKeyword("_REVERSE_Z");
            }
        }

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            base.OnCameraSetup(cmd, ref renderingData);
            //ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void Configure(CommandBuffer cmd, RenderTextureDescriptor cameraTextureDescriptor)
        {
            CreatePersistentHizMap();

            base.Configure(cmd, cameraTextureDescriptor);
            //ConfigureInput(ScriptableRenderPassInput.Depth);  // 需要PreZ
        }

        public override void OnCameraCleanup(CommandBuffer cmd)
        {
            base.OnCameraCleanup(cmd);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (hizShader == null)
                return;

            var cmd = CommandBufferPool.Get("Hiz");

            cmd.SetGlobalVector(s_HizMapSize, new Vector4(C_HizMapSize * 2, C_HizMapSize, 8 - C_HizMapMipBias));
            cmd.SetComputeTextureParam(hizShader, 1, s_SourceTex,
                renderingData.cameraData.renderer.cameraDepthTargetHandle);

            for (int i = 0; i < 2; ++i)
                cmd.SetComputeTextureParam(hizShader, 1, s_TexMaps[i], HizMap, i);
            cmd.DispatchCompute(hizShader, 1, C_HizMapSize * 2 / 8, C_HizMapSize / 8, 1);


            for (int i = 0; i < s_TexMaps.Length; ++i)
                cmd.SetComputeTextureParam(hizShader, 0, s_TexMaps[i], HizMap, i + 1);
            cmd.DispatchCompute(hizShader, 0, 128 / 16, 64 / 8, 1);


            for (int i = 0; i < s_TexMaps.Length; ++i)
                cmd.SetComputeTextureParam(hizShader, 0, s_TexMaps[i], HizMap, i + 4);
            cmd.DispatchCompute(hizShader, 0, 1, 1, 1);

            HizCameraMatrixVP = GL.GetGPUProjectionMatrix(renderingData.cameraData.camera.projectionMatrix, false) *
                                renderingData.cameraData.camera.worldToCameraMatrix;

            cmd.SetGlobalTexture(s_HizMap, HizMap);
            cmd.SetGlobalMatrix(s_HizCameraMatrixVP, HizCameraMatrixVP);

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        // 确保创建的是一张“永久”存在的 RT
        public void CreatePersistentHizMap()
        {
            int width = C_HizMapSize * 2;
            int height = C_HizMapSize;

            // 如果为空，或者还没创建，或者因为某种原因被丢弃了，就重建
            if (HizMap == null || !HizMap.IsCreated())
            {
                if (HizMap != null)
                    HizMap.Release();

                var desc = new RenderTextureDescriptor(width, height, HizRenderTextureFormat, 0, 8);
                // 不要用 GetTemporary，直接 new
                HizMap = new RenderTexture(desc);
                HizMap.name = "HizMap_Persistent";
                HizMap.autoGenerateMips = false;
                HizMap.useMipMap = true;
                HizMap.filterMode = FilterMode.Point;
                HizMap.enableRandomWrite = true;
                HizMap.Create();
                //Debug.Log("HizMap Created/Recreated");
            }
        }

        public static RenderTextureFormat HizRenderTextureFormat
        {
            get
            {
                //部分机型并不是所以可读写的halfbuffer都支持，所以只要其中有一个支持就首先返回那一个
                RenderTextureFormat format = RenderTextureFormat.RFloat;
                if (SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.RFloat))
                    format = RenderTextureFormat.RFloat;
                else if (SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.RGFloat))
                    format = RenderTextureFormat.RGFloat;
                else if (SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGBFloat))
                    format = RenderTextureFormat.ARGBFloat;
                return format;
            }
        }

        public void Cleanup()
        {
            if (HizMap != null)
            {
                HizMap.Release();
                Object.DestroyImmediate(HizMap);
                HizMap = null;
            }
        }
    }
}




