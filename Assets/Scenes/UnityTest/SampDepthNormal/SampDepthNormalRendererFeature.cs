using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class SampDepthNormalRendererFeature : ScriptableRendererFeature
{
    [System.Serializable]
    public class ScreenBlurSettings
    {
        [Header("General")]
        public bool isEnabled = true;
        public int passID = 0;
        public RenderPassEvent injectionPoint = RenderPassEvent.AfterRenderingTransparents;
        public Shader shader;
    }

    class ScreenBlurPass : ScriptableRenderPass
    {
        private const string DebugMaskViewKeyword = "DEBUG_SampDepthNormal";
        private int passID = 0;

        private readonly ScreenBlurSettings settings;
        private readonly Material material;
        private readonly ProfilingSampler passProfilingSampler = new ProfilingSampler("SampDepthNormal");

        private RTHandle sourceRT;
        private RTHandle tempRT;

        public ScreenBlurPass(ScreenBlurSettings settings, Material material)
        {
            this.settings = settings;
            this.material = material;
        }

        public void Setup(RTHandle sourceColor)
        {
            this.sourceRT = sourceColor;
        }


        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            if (!settings.isEnabled)
                return;

            passID = settings.passID;

            var descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;

            var fullDescriptor = descriptor;

            descriptor.width = Mathf.Max(1, descriptor.width);
            descriptor.height = Mathf.Max(1, descriptor.height);

            RenderingUtils.ReAllocateIfNeeded(
                ref tempRT,
                descriptor,
                FilterMode.Bilinear,
                TextureWrapMode.Clamp,
                name: "_SampDepthNormalTempRT"
            );
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (material == null || sourceRT == null)
                return;
            if (!settings.isEnabled)
                return;

            CommandBuffer cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, passProfilingSampler))
            {
                CoreUtils.SetKeyword(material, DebugMaskViewKeyword, settings.isEnabled);

                cmd.SetRenderTarget(tempRT);
                cmd.ClearRenderTarget(true, true, Color.clear);

                Blitter.BlitCameraTexture(cmd, sourceRT, tempRT, material, passID);

                Blitter.BlitCameraTexture(cmd, tempRT, sourceRT);
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        public void Dispose()
        {
            tempRT?.Release();
            tempRT = null;
            sourceRT?.Release();
            sourceRT = null;
        }
    }

    public ScreenBlurSettings settings = new ScreenBlurSettings();

    private Material material;
    private ScreenBlurPass pass;

    public override void Create()
    {
        if (settings.shader == null)
            settings.shader = Shader.Find("Hidden/Custom/SampDepthNormalRendererFeature");

        if (settings.shader != null)
            material = CoreUtils.CreateEngineMaterial(settings.shader);

        pass = new ScreenBlurPass(settings, material)
        {
            renderPassEvent = settings.injectionPoint
        };
    }

    public override void SetupRenderPasses(ScriptableRenderer renderer, in RenderingData renderingData)
    {
        if (pass == null || material == null)
            return;

        pass.Setup(renderer.cameraColorTargetHandle);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (pass == null || material == null)
            return;

        pass.renderPassEvent = settings.injectionPoint;

        CameraType cameraType = renderingData.cameraData.cameraType;

        if (cameraType == CameraType.Preview)
            return;

        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        pass?.Dispose();
        pass = null;

        CoreUtils.Destroy(material);
        material = null;
    }
}
