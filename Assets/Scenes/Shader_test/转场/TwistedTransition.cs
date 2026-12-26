using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Demo 转场：截屏画面 A → 中心漩涡扭曲 → 淡出并露出实时画面 B。<br/>
/// 挂在独立空物体（可预制件），通过 <see cref="PlayTransition"/> 或 <see cref="ISceneTransition"/> 触发；
/// 需指定参与截屏与合成的 <see cref="targetCamera"/>（通常为主相机）。
/// </summary>
[DisallowMultipleComponent]
public class TwistedTransition: MonoBehaviour, ISceneTransition
{
    static readonly int FrozenTexId = Shader.PropertyToID("_FrozenTex");
    static readonly int TTParams1Id = Shader.PropertyToID("_ttParams1");    // _speed、_distortPow、_distortIntensity、0
    static readonly int TTParams2Id = Shader.PropertyToID("_ttParams2");    // _TransitionTime、_Reveal、_DistortScale、0

    [Header("相机")]
    [Tooltip("参与截屏与合成的相机。留空时在运行时尝试使用 Camera.main")]
    [SerializeField]
    Camera targetCamera;

    [Header("时间")]
    [Tooltip("漩涡维持时长（秒），此阶段仅显示扭曲后的画面 A")]
    [Min(0f)]
    [SerializeField]
    float holdDuration = 2f;

    [Tooltip("淡出时长（秒）：画面 A 淡出、扭曲减弱、画面 B 渐显")]
    [Min(0.01f)]
    [SerializeField]
    float fadeDuration = 1f;

    [Header("漩涡扭曲")]
    [SerializeField]
    float swirlSpeed = 1f;

    [Range(0f, 5f)]
    [SerializeField]
    float distortPow = 2f;

    [Range(0f, 20f)]
    [SerializeField]
    float distortIntensity = 2f;

    [Header("性能")]
    [Tooltip("冻结帧画面 A 降采样倍数")]
    [Range(1, 4)]
    [SerializeField]
    int frozenDownsample = 2;

    [Tooltip("勾选：每次转场结束后释放合成用临时 RT，省显存；不勾选：保留池化")]
    [SerializeField]
    bool releaseTempOnFinish = true;

    [Header("资源")]
    [SerializeField]
    Shader fullscreenShader;

    [SerializeField]
    RenderPassEvent injectionPoint = RenderPassEvent.AfterRenderingPostProcessing;

    Material _material;
    TeleportTransitionCapturePass _capturePass;
    TeleportTransitionRenderPass _compositePass;
    Coroutine _transitionRoutine;

    RTHandle _frozenFrameHandle;
    RTHandle _tempColor;

    bool _pendingCapture;
    bool _captureDone;
    bool _isCompositing;
    float _reveal;
    float _distortScale = 1f;
    float _transitionTime;

    Action _onComplete;

    public bool IsTransitioning => _pendingCapture || _isCompositing;

    public Camera TargetCamera => targetCamera;

    int FrozenDownsample => Mathf.Clamp(frozenDownsample, 1, 4);

    void Awake()
    {
        ResolveTargetCamera();
        EnsureMaterial();
        _capturePass = new TeleportTransitionCapturePass(this)
        {
            renderPassEvent = injectionPoint
        };
        _compositePass = new TeleportTransitionRenderPass(this)
        {
            renderPassEvent = injectionPoint
        };
    }

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        CancelTransition();
    }

    void OnDestroy()
    {
        ReleaseResources();
    }

    void OnValidate()
    {
        holdDuration = Mathf.Max(0f, holdDuration);
        fadeDuration = Mathf.Max(0.01f, fadeDuration);
        frozenDownsample = Mathf.Clamp(frozenDownsample, 1, 4);
    }

    /// <summary>
    /// 设置参与转场的相机（切换主相机时调用）。
    /// </summary>
    public void SetTargetCamera(Camera camera)
    {
        if (targetCamera == camera)
            return;

        targetCamera = camera;
        ReleaseTempColor();
        ReleaseFrozenFrame();
    }

    void ResolveTargetCamera()
    {
        if (targetCamera != null)
            return;

        targetCamera = Camera.main;
        if (targetCamera == null)
            Debug.LogWarning($"{nameof(TwistedTransition)}：未指定 Target Camera 且找不到 Camera.main", this);
    }

    /// <inheritdoc />
    public void Play(Action onMidTransition, Action onComplete = null, Action onCaptured = null)
    {
        PlayTransition(onMidTransition, onComplete, onCaptured);
    }

    /// <inheritdoc />
    public void Cancel()
    {
        CancelTransition();
    }

    /// <summary>
    /// 开始转场：截屏 A → <paramref name="onMidTransition"/> → 扭曲/淡出
    /// </summary>
    public void PlayTransition(Action onMidTransition)
    {
        PlayTransition(onMidTransition, null, null);
    }

    /// <summary>
    /// 开始转场，并可选注册截屏完成、转场结束回调
    /// </summary>
    public void PlayTransition(Action onMidTransition, Action onComplete, Action onCaptured = null)
    {
        if (!Application.isPlaying)
        {
            onCaptured?.Invoke();
            onMidTransition?.Invoke();
            onComplete?.Invoke();
            return;
        }

        if (IsTransitioning)
        {
            Debug.LogWarning($"{nameof(TwistedTransition)}：转场进行中，忽略重复请求", this);
            return;
        }

        ResolveTargetCamera();
        if (targetCamera == null)
        {
            Debug.LogError($"{nameof(TwistedTransition)}：无有效 Target Camera，无法转场", this);
            onCaptured?.Invoke();
            onMidTransition?.Invoke();
            onComplete?.Invoke();
            return;
        }

        if (_transitionRoutine != null)
            StopCoroutine(_transitionRoutine);

        _onComplete = onComplete;
        _transitionRoutine = StartCoroutine(TransitionRoutine(onMidTransition, onCaptured));
    }

    IEnumerator TransitionRoutine(Action onMidTransition, Action onCaptured)
    {
        _pendingCapture = true;
        _captureDone = false;

        while (!_captureDone)
            yield return null;

        _pendingCapture = false;

        ApplyStaticMaterialProperties();

        onCaptured?.Invoke();
        onMidTransition?.Invoke();

        _isCompositing = true;
        _reveal = 0f;
        _distortScale = 1f;
        _transitionTime = 0f;
        ApplyDynamicMaterialProperties();

        float elapsed = 0f;
        float totalDuration = holdDuration + fadeDuration;

        while (elapsed < totalDuration)
        {
            elapsed += Time.deltaTime;
            UpdateTransitionParams(elapsed);
            yield return null;
        }

        _reveal = 1f;
        _distortScale = 0f;
        ApplyDynamicMaterialProperties();
        CompleteTransition();
    }

    void UpdateTransitionParams(float elapsed)
    {
        _transitionTime = elapsed;

        if (elapsed <= holdDuration)
        {
            _reveal = 0f;
            _distortScale = 1f;
        }
        else
        {
            float fadeT = Mathf.Clamp01((elapsed - holdDuration) / fadeDuration);
            _reveal = fadeT;
            _distortScale = 1f - fadeT;
        }

        ApplyDynamicMaterialProperties();
    }

    void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (targetCamera == null || camera != targetCamera)
            return;

        var renderer = camera.GetUniversalAdditionalCameraData().scriptableRenderer;

        if (_pendingCapture && !_captureDone)
        {
            _capturePass.renderPassEvent = injectionPoint;
            renderer.EnqueuePass(_capturePass);
        }

        if (_isCompositing && _material != null && _frozenFrameHandle != null)
        {
            _compositePass.renderPassEvent = injectionPoint;
            renderer.EnqueuePass(_compositePass);
        }
    }

    /// <summary>冻结纹理与扭曲静态参数，截屏完成后设一次 </summary>
    void ApplyStaticMaterialProperties()
    {
        if (_material == null || _frozenFrameHandle == null)
            return;

        _material.SetTexture(FrozenTexId, _frozenFrameHandle);
        _material.SetVector(TTParams1Id, new Vector4(swirlSpeed, distortPow, distortIntensity, 0));
    }

    /// <summary>每帧由协程更新：局部时间、淡出、扭曲衰减 </summary>
    void ApplyDynamicMaterialProperties()
    {
        if (_material == null)
            return;

        _material.SetVector(TTParams2Id, new Vector4(_transitionTime, _distortScale, _reveal, 0));
    }

    void CompleteTransition()
    {
        var complete = _onComplete;
        FinishTransition();
        complete?.Invoke();
    }

    void FinishTransition()
    {
        _transitionRoutine = null;
        _pendingCapture = false;
        _captureDone = false;
        _isCompositing = false;
        _reveal = 0f;
        _distortScale = 1f;
        _transitionTime = 0f;
        _onComplete = null;

        ReleaseFrozenFrame();

        if (releaseTempOnFinish)
            ReleaseTempColor();
    }

    /// <summary>
    /// 立即中止转场并释放冻结帧
    /// </summary>
    public void CancelTransition()
    {
        if (_transitionRoutine != null)
        {
            StopCoroutine(_transitionRoutine);
            _transitionRoutine = null;
        }

        FinishTransition();
    }

    void EnsureMaterial()
    {
        if (fullscreenShader == null)
            fullscreenShader = Shader.Find("Hidden/Custom/TeleportTransitionFullscreen");

        if (fullscreenShader == null)
        {
            Debug.LogError($"{nameof(TwistedTransition)}：未找到全屏 Shader ", this);
            return;
        }

        if (_material == null)
            _material = CoreUtils.CreateEngineMaterial(fullscreenShader);
    }

    void ReleaseFrozenFrame()
    {
        _frozenFrameHandle?.Release();
        _frozenFrameHandle = null;
    }

    void ReleaseTempColor()
    {
        _tempColor?.Release();
        _tempColor = null;
    }

    void ReleaseResources()
    {
        ReleaseTempColor();
        ReleaseFrozenFrame();

        if (_material != null)
        {
            CoreUtils.Destroy(_material);
            _material = null;
        }
    }

    static void ApplyDownsample(ref RenderTextureDescriptor descriptor, int downsample)
    {
        downsample = Mathf.Max(1, downsample);
        descriptor.width = Mathf.Max(1, descriptor.width / downsample);
        descriptor.height = Mathf.Max(1, descriptor.height / downsample);
    }

    sealed class TeleportTransitionCapturePass : ScriptableRenderPass
    {
        readonly TwistedTransition owner;
        new readonly ProfilingSampler profilingSampler = new ProfilingSampler("TeleportTransitionCapture");

        RTHandle sourceColor;

        public TeleportTransitionCapturePass(TwistedTransition owner)
        {
            this.owner = owner;
        }

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            if (!owner._pendingCapture || owner._captureDone)
                return;

            sourceColor = renderingData.cameraData.renderer.cameraColorTargetHandle;

            var descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            ApplyDownsample(ref descriptor, owner.FrozenDownsample);

            RenderingUtils.ReAllocateIfNeeded(
                ref owner._frozenFrameHandle,
                descriptor,
                FilterMode.Bilinear,
                TextureWrapMode.Clamp,
                name: "_TeleportTransitionFrozenFrame"
            );
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (!owner._pendingCapture || owner._captureDone || sourceColor == null || owner._frozenFrameHandle == null)
                return;

            CommandBuffer cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, profilingSampler))
            {
                Blitter.BlitCameraTexture(cmd, sourceColor, owner._frozenFrameHandle);
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);

            owner._captureDone = true;
        }
    }

    sealed class TeleportTransitionRenderPass : ScriptableRenderPass
    {
        readonly TwistedTransition owner;
        new readonly ProfilingSampler profilingSampler = new ProfilingSampler("TeleportTransitionComposite");

        RTHandle sourceColor;

        public TeleportTransitionRenderPass(TwistedTransition owner)
        {
            this.owner = owner;
        }

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            if (!owner._isCompositing || owner._material == null || owner._frozenFrameHandle == null)
                return;

            sourceColor = renderingData.cameraData.renderer.cameraColorTargetHandle;

            var descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            ApplyDownsample(ref descriptor, owner.FrozenDownsample);

            RenderingUtils.ReAllocateIfNeeded(
                ref owner._tempColor,
                descriptor,
                FilterMode.Bilinear,
                TextureWrapMode.Clamp,
                name: "_TeleportTransitionTemp"
            );
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (!owner._isCompositing || sourceColor == null || owner._material == null || owner._frozenFrameHandle == null)
                return;

            CommandBuffer cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, profilingSampler))
            {
                Blitter.BlitCameraTexture(cmd, sourceColor, owner._tempColor, owner._material, 0);
                Blitter.BlitCameraTexture(cmd, owner._tempColor, sourceColor);
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }
}
