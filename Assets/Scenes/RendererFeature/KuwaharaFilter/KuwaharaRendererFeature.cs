using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed class KuwaharaRendererFeature : ScriptableRendererFeature
{
    [SerializeField] Shader classicShader;
    [SerializeField] Shader generalizedShader;
    [SerializeField] Shader anisotropicShader;

    Material classic, generalized, anisotropic;
    KuwaharaPass pass;

    public override void Create()
    {
        Dispose(true);
        classic = CreateMaterial(classicShader);
        generalized = CreateMaterial(generalizedShader);
        anisotropic = CreateMaterial(anisotropicShader);
        pass = new KuwaharaPass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
    }

    static Material CreateMaterial(Shader shader)
    {
        if (shader == null)
            return null;

        var material = CoreUtils.CreateEngineMaterial(shader);
        material.EnableKeyword("KUWAHARA_URP");
        return material;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        ref var camera = ref renderingData.cameraData;
        if (!camera.postProcessEnabled || !camera.resolveFinalTarget ||
            (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView))
            return;

        var settings = VolumeManager.instance.stack.GetComponent<KuwaharaVolume>();
        if (settings == null || !settings.IsActive())
            return;

        var material = settings.mode.value switch
        {
            KuwaharaMode.Generalized => generalized,
            KuwaharaMode.Anisotropic => anisotropic,
            _ => classic
        };
        if (material == null)
            return;

        pass.Setup(settings, material);
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        pass?.Release();
        CoreUtils.Destroy(classic);
        CoreUtils.Destroy(generalized);
        CoreUtils.Destroy(anisotropic);
    }

    sealed class KuwaharaPass : ScriptableRenderPass
    {
        readonly ProfilingSampler sampler = new ProfilingSampler("Kuwahara Filter");
        RTHandle color, reduced, tensor, blur;
        Material material;
        KuwaharaVolume settings;

        public void Setup(KuwaharaVolume volume, Material filter)
        {
            settings = volume;
            material = filter;
            ConfigureInput(ScriptableRenderPassInput.Color);
        }

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            var desc = renderingData.cameraData.cameraTargetDescriptor;
            desc.depthBufferBits = 0;
            desc.msaaSamples = 1;
            desc.bindMS = false;
            if (settings.halfResolution.value)
            {
                desc.width = (desc.width + 1) / 2;
                desc.height = (desc.height + 1) / 2;
                RenderingUtils.ReAllocateIfNeeded(ref reduced, desc, FilterMode.Bilinear, name: "_KuwaharaReduced");
            }
            else if (reduced != null)
            {
                reduced.Release();
                reduced = null;
            }

            RenderingUtils.ReAllocateIfNeeded(ref color, desc, FilterMode.Bilinear, name: "_KuwaharaColor");
            material.SetVector("_KuwaharaTexelSize", new Vector4(1f / desc.width, 1f / desc.height, desc.width, desc.height));

            // The cross derivative and the orientation angle are signed.
            if (settings.mode.value == KuwaharaMode.Anisotropic)
            {
                desc.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
                RenderingUtils.ReAllocateIfNeeded(ref tensor, desc, FilterMode.Bilinear, name: "_KuwaharaTensor");
                RenderingUtils.ReAllocateIfNeeded(ref blur, desc, FilterMode.Bilinear, name: "_KuwaharaBlur");
            }
        }

        void SetParameters()
        {
            int size = settings.kernelSize.value;
            material.SetFloat("_Intensity", settings.intensity.value);
            if (settings.mode.value == KuwaharaMode.Classic)
            {
                material.SetInt("_KernelSize", size);
                material.SetInt("_MinKernelSize", Mathf.Min(size, settings.minKernelSize.value));
                material.SetInt("_AnimateSize", settings.animateKernelSize.value ? 1 : 0);
                material.SetFloat("_SizeAnimationSpeed", settings.sizeAnimationSpeed.value);
                material.SetFloat("_NoiseFrequency", settings.noiseFrequency.value);
                return;
            }

            bool directional = settings.mode.value == KuwaharaMode.Anisotropic;
            size = Mathf.Max(2, size);
            material.SetInt("_KernelSize", size);
            CoreUtils.SetKeyword(material, "KUWAHARA_SPARSE", settings.sparseSampling.value);
            CoreUtils.SetKeyword(material, "KUWAHARA_SYMMETRY", settings.symmetricWeights.value);
            material.SetFloat("_Q", settings.sharpness.value);
            material.SetFloat("_Hardness", settings.hardness.value);
            material.SetFloat("_ZeroCrossing", settings.zeroCrossing.value);
            float automaticZeta = (directional ? 2f : 4f) / size;
            material.SetFloat("_Zeta", settings.useZeta.value ? settings.zeta.value : automaticZeta);
            if (directional)
                material.SetFloat("_Alpha", settings.alpha.value);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.renderer.cameraColorTargetHandle;
            SetParameters();
            var cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, sampler))
            {
                // Keep every iteration and the orientation field on the same pixel grid.
                RTHandle input = reduced ?? camera;
                if (reduced != null)
                    Blitter.BlitCameraTexture(cmd, camera, reduced, 0f, true);

                int filterPass = 0;
                if (settings.mode.value == KuwaharaMode.Anisotropic)
                {
                    // Compute the orientation field once from the unfiltered image.
                    Blitter.BlitCameraTexture(cmd, input, tensor, material, 0);
                    Blitter.BlitCameraTexture(cmd, tensor, blur, material, 1);
                    Blitter.BlitCameraTexture(cmd, blur, tensor, material, 2);
                    material.SetTexture("_TFM", tensor.rt);
                    filterPass = 3;
                }

                RTHandle source = input;
                for (int i = 0; i < settings.passes.value; i++)
                {
                    RTHandle destination = source == input ? color : input;
                    Blitter.BlitCameraTexture(cmd, source, destination, material, filterPass);
                    source = destination;
                }
                if (source != camera)
                    Blitter.BlitCameraTexture(cmd, source, camera, 0f, reduced != null);
            }
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        public void Release()
        {
            color?.Release();
            reduced?.Release();
            tensor?.Release();
            blur?.Release();
        }
    }
}
