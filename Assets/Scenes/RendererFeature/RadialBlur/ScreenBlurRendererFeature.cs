using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public enum GaussianKernelSize
{
    K3x3 = 0,
    K5x5 = 1,
    K7x7 = 2,
}

public enum ScreenBlurMode
{
    FullScreen = 0,
    CenterClear = 1,
    DepthOfFieldHQ = 3,
    DepthOfFieldBokeh = 4,
}

public class ScreenBlurRendererFeature : ScriptableRendererFeature
{
    [System.Serializable]
    public class ScreenBlurSettings
    {
        [Header("General")]
        public bool isEnabled = true;
        public RenderPassEvent injectionPoint = RenderPassEvent.AfterRenderingTransparents;
        public bool runInSceneView = false;
        public bool runOnOverlayCamera = false;
        [Range(1, 4)] public int downsample = 1;

        [Header("Shader")]
        public Shader shader;

        [Header("Sceen Blur Params")]
        public GaussianKernelSize kernelSize = GaussianKernelSize.K3x3;
        [HideInInspector][Range(1, 16)] public int level = 8;
        [Range(0f, 1f)] public float distance = 0.01f;
        //public Vector2 center = new Vector2(0.5f, 0.5f);
        [Range(0f, 1f)] public float intensity = 1f;

        [Tooltip("全屏模糊 / 中心清晰 / 景深(去光晕) / 景深(散景)")]
        public ScreenBlurMode mode = ScreenBlurMode.FullScreen;

        [Header("Depth Of Field")]
        [Min(0.1f)] public float focusDistance = 10f;
        [Min(0f)] public float focusRange = 2f;
        [Min(0.01f)] public float focusFalloff = 8f;
        [Range(1f, 10f)] public float bokehRadius = 4f;
        public bool blurNear = true;
        public bool blurFar = true;

        [Header("Debug")]
        public bool debugMaskView = false;
        public float rotationAngle = 0;
        [Range(0f, 0.9999f)] public float smoothstepL = 0f;
        [Range(0f, 1f)] public float smoothstepH = 1f;

    }

    class ScreenBlurPass : ScriptableRenderPass
    {
        private static readonly int LevelId = Shader.PropertyToID("_Level");
        private static readonly int DistanceId = Shader.PropertyToID("_Distance");
        //private static readonly int CenterId = Shader.PropertyToID("_Center");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int ModeId = Shader.PropertyToID("_mode");
        private static readonly int RotationAngle = Shader.PropertyToID("_rotationAngle");
        private static readonly int SmoothstepLId = Shader.PropertyToID("_smoothstepL");
        private static readonly int SmoothstepHId = Shader.PropertyToID("_smoothstepH");
        private static readonly int FocusDistanceId = Shader.PropertyToID("_FocusDistance");
        private static readonly int FocusRangeId = Shader.PropertyToID("_FocusRange");
        private static readonly int FocusFalloffId = Shader.PropertyToID("_FocusFalloff");
        private static readonly int BlurNearId = Shader.PropertyToID("_BlurNear");
        private static readonly int BlurFarId = Shader.PropertyToID("_BlurFar");
        private static readonly int BokehRadiusId = Shader.PropertyToID("_BokehRadius");
        private static readonly int CoCTexId = Shader.PropertyToID("_CoCTex");
        private static readonly int DoFTexId = Shader.PropertyToID("_DoFTex");
        private static readonly int LowBlurTexId = Shader.PropertyToID("_RadialBlurLowTex");
        private static readonly int BlurDirectionId = Shader.PropertyToID("_BlurDirection");

        private const string DebugMaskViewKeyword = "DEBUG_MASK_VIEW";
        private const string Kernel5x5Keyword = "KERNEL_5X5";
        private const string Kernel7x7Keyword = "KERNEL_7X7";
        private const int PassGaussianBlur = 1;
        private const int PassGaussianComposite = 2;
        private const int PassDofCoCBlur = 3;
        private const int PassDofCoCComposite = 4;
        private const int PassDofBokehCoc = 5;
        private const int PassDofBokehPreFilter = 6;
        private const int PassDofBokeh = 7;
        private const int PassDofBokehPostFilter = 8;
        private const int PassDofBokehCombine = 9;

        private static readonly Vector4 BlurDirHorizontal = new Vector4(1f, 0f, 0f, 0f);
        private static readonly Vector4 BlurDirVertical   = new Vector4(0f, 1f, 0f, 0f);

        private readonly ScreenBlurSettings settings;
        private readonly Material material;
        private readonly ProfilingSampler passProfilingSampler = new ProfilingSampler("RadialBlur");

        private RTHandle sourceColor;
        private RTHandle tempColorH;
        private RTHandle tempColorV;
        private RTHandle compositeColor;
        private RTHandle cocRT;
        private RuntimeParams runtimeParams;

        private struct RuntimeParams
        {
            public bool shouldRender;
            public int downsample;
            public int level;
            public float distance;
            //public Vector2 center;
            public float centerPow;
            public float intensity;
            public ScreenBlurMode mode;
            public bool debugMaskView;
            public float rotationAngle;
            public float smoothstepL;
            public float smoothstepH;
            public float focusDistance;
            public float focusRange;
            public float focusFalloff;
            public float bokehRadius;
            public bool blurNear;
            public bool blurFar;
            public GaussianKernelSize kernelSize;
        }

        public ScreenBlurPass(ScreenBlurSettings settings, Material material)
        {
            this.settings = settings;
            this.material = material;
        }

        public void Setup(RTHandle sourceColor)
        {
            this.sourceColor = sourceColor;
        }

        private void UpdateRuntimeParams(ref RenderingData renderingData)
        {
            runtimeParams.shouldRender = settings.isEnabled;
            runtimeParams.downsample = Mathf.Max(1, settings.downsample);
            runtimeParams.level = Mathf.Max(1, settings.level);
            runtimeParams.distance = settings.distance * 0.02f;
            //runtimeParams.center = settings.center;
            runtimeParams.intensity = settings.intensity;
            runtimeParams.mode = settings.mode;
            runtimeParams.debugMaskView = settings.debugMaskView;
            runtimeParams.smoothstepL = settings.smoothstepL;
            runtimeParams.rotationAngle = settings.rotationAngle;
            runtimeParams.smoothstepH = settings.smoothstepH;
            runtimeParams.focusDistance = Mathf.Max(0.1f, settings.focusDistance);
            runtimeParams.focusRange = Mathf.Max(0f, settings.focusRange);
            runtimeParams.focusFalloff = Mathf.Max(0.01f, settings.focusFalloff);
            runtimeParams.bokehRadius = Mathf.Clamp(settings.bokehRadius, 1f, 10f);
            runtimeParams.blurNear = settings.blurNear;
            runtimeParams.blurFar = settings.blurFar;
            runtimeParams.kernelSize = settings.kernelSize;

            var volume = VolumeManager.instance.stack.GetComponent<ScreenBlurVolume>();
            if (volume == null)
                return;

            if (volume.enableEffect.overrideState)
                runtimeParams.shouldRender = volume.enableEffect.value;

            if (!runtimeParams.shouldRender)
                return;

            if (volume.downsample.overrideState)
                runtimeParams.downsample = Mathf.Max(1, volume.downsample.value);
            if (volume.level.overrideState)
                runtimeParams.level = Mathf.Max(1, volume.level.value);
            if (volume.distance.overrideState)
                runtimeParams.distance = volume.distance.value * 0.02f;
            //if (volume.center.overrideState)
            //    runtimeParams.center = volume.center.value;
            if (volume.intensity.overrideState)
                runtimeParams.intensity = volume.intensity.value;
            if (volume.mode.overrideState)
                runtimeParams.mode = volume.mode.value;
            if (volume.debugMaskView.overrideState)
                runtimeParams.debugMaskView = volume.debugMaskView.value;
            if (volume.rotationAngle.overrideState)
                runtimeParams.rotationAngle = volume.rotationAngle.value;
            if (volume.smoothstepL.overrideState)
                runtimeParams.smoothstepL = volume.smoothstepL.value;
            if (volume.smoothstepH.overrideState)
                runtimeParams.smoothstepH = volume.smoothstepH.value;
            if (volume.focusDistance.overrideState)
                runtimeParams.focusDistance = Mathf.Max(0.1f, volume.focusDistance.value);
            if (volume.focusRange.overrideState)
                runtimeParams.focusRange = Mathf.Max(0f, volume.focusRange.value);
            if (volume.focusFalloff.overrideState)
                runtimeParams.focusFalloff = Mathf.Max(0.01f, volume.focusFalloff.value);
            if (volume.bokehRadius.overrideState)
                runtimeParams.bokehRadius = Mathf.Clamp(volume.bokehRadius.value, 1f, 10f);
            if (volume.blurNear.overrideState)
                runtimeParams.blurNear = volume.blurNear.value;
            if (volume.blurFar.overrideState)
                runtimeParams.blurFar = volume.blurFar.value;
            if (volume.kernelSize.overrideState)
                runtimeParams.kernelSize = volume.kernelSize.value;

            // 已删除的简化景深（旧枚举值 2）改走去光晕路径
            if ((int)runtimeParams.mode == 2)
                runtimeParams.mode = ScreenBlurMode.DepthOfFieldHQ;
        }

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            UpdateRuntimeParams(ref renderingData);
            if (!runtimeParams.shouldRender)
                return;

            var descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;

            var fullDescriptor = descriptor;
            bool useBokeh = runtimeParams.mode == ScreenBlurMode.DepthOfFieldBokeh;

            if (useBokeh)
            {
                var cocDescriptor = fullDescriptor;
                cocDescriptor.graphicsFormat = GraphicsFormat.R16_SFloat;
                RenderingUtils.ReAllocateIfNeeded(
                    ref cocRT,
                    cocDescriptor,
                    FilterMode.Bilinear,
                    TextureWrapMode.Clamp,
                    name: "_ScreenBlurCoC"
                );

                // 有符号 CoC 写在 alpha，必须用带 alpha 的 HDR 格式
                descriptor.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
            }

            int ds = runtimeParams.downsample;
            descriptor.width = Mathf.Max(1, descriptor.width / ds);
            descriptor.height = Mathf.Max(1, descriptor.height / ds);

            RenderingUtils.ReAllocateIfNeeded(
                ref tempColorH,
                descriptor,
                FilterMode.Bilinear,
                TextureWrapMode.Clamp,
                name: "_RadialBlurTempColorH"
            );

            RenderingUtils.ReAllocateIfNeeded(
                ref tempColorV,
                descriptor,
                FilterMode.Bilinear,
                TextureWrapMode.Clamp,
                name: "_RadialBlurTempColorV"
            );

            RenderingUtils.ReAllocateIfNeeded(
                ref compositeColor,
                fullDescriptor,
                FilterMode.Bilinear,
                TextureWrapMode.Clamp,
                name: "_RadialBlurCompositeColor"
            );
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (material == null || sourceColor == null)
                return;
            if (!runtimeParams.shouldRender)
                return;

            CommandBuffer cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, passProfilingSampler))
            {
                material.SetInt(LevelId, runtimeParams.level);
                material.SetFloat(DistanceId, runtimeParams.distance);
                //material.SetVector(CenterId, runtimeParams.center);
                material.SetFloat(IntensityId, runtimeParams.intensity);
                material.SetFloat(ModeId, (float)runtimeParams.mode);
                material.SetFloat(RotationAngle, runtimeParams.rotationAngle);
                material.SetFloat(SmoothstepLId, runtimeParams.smoothstepL);
                material.SetFloat(SmoothstepHId, Mathf.Max(runtimeParams.smoothstepH, runtimeParams.smoothstepL + 1e-4f));
                material.SetFloat(FocusDistanceId, runtimeParams.focusDistance);
                material.SetFloat(FocusRangeId, runtimeParams.focusRange);
                material.SetFloat(FocusFalloffId, runtimeParams.focusFalloff);
                material.SetFloat(BokehRadiusId, runtimeParams.bokehRadius);
                material.SetFloat(BlurNearId, runtimeParams.blurNear ? 1f : 0f);
                material.SetFloat(BlurFarId, runtimeParams.blurFar ? 1f : 0f);
                CoreUtils.SetKeyword(material, DebugMaskViewKeyword, runtimeParams.debugMaskView);
                CoreUtils.SetKeyword(material, Kernel5x5Keyword, runtimeParams.kernelSize == GaussianKernelSize.K5x5);
                CoreUtils.SetKeyword(material, Kernel7x7Keyword, runtimeParams.kernelSize == GaussianKernelSize.K7x7);

                if (runtimeParams.mode == ScreenBlurMode.DepthOfFieldBokeh)
                {
                    ExecuteBokehDof(cmd);
                }
                else
                {
                    bool useDofHq = runtimeParams.mode == ScreenBlurMode.DepthOfFieldHQ;
                    int blurPass = useDofHq ? PassDofCoCBlur : PassGaussianBlur;
                    int compositePass = useDofHq ? PassDofCoCComposite : PassGaussianComposite;

                    cmd.SetGlobalVector(BlurDirectionId, BlurDirHorizontal);
                    Blitter.BlitCameraTexture(cmd, sourceColor, tempColorH, material, blurPass);

                    cmd.SetGlobalVector(BlurDirectionId, BlurDirVertical);
                    Blitter.BlitCameraTexture(cmd, tempColorH, tempColorV, material, blurPass);

                    cmd.SetGlobalTexture(LowBlurTexId, tempColorV.nameID);
                    Blitter.BlitCameraTexture(cmd, sourceColor, compositeColor, material, compositePass);

                    Blitter.BlitCameraTexture(cmd, compositeColor, sourceColor);
                }
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        private void ExecuteBokehDof(CommandBuffer cmd)
        {
            if (cocRT == null)
                return;

            Blitter.BlitCameraTexture(cmd, sourceColor, cocRT, material, PassDofBokehCoc);

            cmd.SetGlobalTexture(CoCTexId, cocRT.nameID);
            Blitter.BlitCameraTexture(cmd, sourceColor, tempColorH, material, PassDofBokehPreFilter);

            Blitter.BlitCameraTexture(cmd, tempColorH, tempColorV, material, PassDofBokeh);
            Blitter.BlitCameraTexture(cmd, tempColorV, tempColorH, material, PassDofBokehPostFilter);

            cmd.SetGlobalTexture(DoFTexId, tempColorH.nameID);
            Blitter.BlitCameraTexture(cmd, sourceColor, compositeColor, material, PassDofBokehCombine);
            Blitter.BlitCameraTexture(cmd, compositeColor, sourceColor);
        }

        public void Dispose()
        {
            tempColorH?.Release();
            tempColorH = null;
            tempColorV?.Release();
            tempColorV = null;
            compositeColor?.Release();
            compositeColor = null;
            cocRT?.Release();
            cocRT = null;
        }
    }

    public ScreenBlurSettings settings = new ScreenBlurSettings();

    private Material material;
    private ScreenBlurPass pass;

    public override void Create()
    {
        if (settings.shader == null)
            settings.shader = Shader.Find("Hidden/Custom/ScreenBlurRendererFeature");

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
        if (!settings.runInSceneView && cameraType == CameraType.SceneView)
            return;
        if (cameraType == CameraType.Preview)
            return;
        if (!settings.runOnOverlayCamera && renderingData.cameraData.renderType == CameraRenderType.Overlay)
            return;

        pass.ConfigureInput(ScriptableRenderPassInput.Depth);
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
