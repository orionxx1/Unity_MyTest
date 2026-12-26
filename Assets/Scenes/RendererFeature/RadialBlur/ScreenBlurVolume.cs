using UnityEngine;
using UnityEngine.Rendering;

[System.Serializable]
public sealed class GaussianKernelSizeParameter : VolumeParameter<GaussianKernelSize>
{
    public GaussianKernelSizeParameter(GaussianKernelSize value, bool overrideState = false)
        : base(value, overrideState) { }
}

[System.Serializable]
public sealed class ScreenBlurModeParameter : VolumeParameter<ScreenBlurMode>
{
    public ScreenBlurModeParameter(ScreenBlurMode value, bool overrideState = false)
        : base(value, overrideState) { }
}

[System.Serializable]
[VolumeComponentMenu("Custom/Blur")]
public sealed class ScreenBlurVolume : VolumeComponent
{
    public BoolParameter enableEffect = new BoolParameter(false);

    [InspectorName("降采样"), Tooltip("1 means full resolution, 2/4 reduces blur cost.")]
    public ClampedIntParameter downsample = new ClampedIntParameter(1, 1, 4);
    [InspectorName("高斯核尺寸")]
    public GaussianKernelSizeParameter kernelSize = new GaussianKernelSizeParameter(GaussianKernelSize.K3x3);
    [InspectorName("模糊次数")]
    [HideInInspector] public ClampedIntParameter level = new ClampedIntParameter(8, 1, 16);
    [InspectorName("模糊强度")]
    public ClampedFloatParameter distance = new ClampedFloatParameter(0.1f, 0f, 1f);
    //[InspectorName("中心")]
    //public Vector2Parameter center = new Vector2Parameter(new Vector2(0.5f, 0.5f));
    [InspectorName("模糊比例")]
    public ClampedFloatParameter intensity = new ClampedFloatParameter(1f, 0f, 1f);
    [InspectorName("模糊模式"), Tooltip("全屏模糊 / 中心清晰 / 景深(去光晕) / 景深(散景)")]
    public ScreenBlurModeParameter mode = new ScreenBlurModeParameter(ScreenBlurMode.FullScreen);
    [InspectorName("合焦距离"), Tooltip("眼睛空间距离（米），该距离附近保持清晰")]
    public MinFloatParameter focusDistance = new MinFloatParameter(10f, 0.1f);
    [InspectorName("清晰范围"), Tooltip("合焦距离两侧完全清晰的半宽（米）")]
    public MinFloatParameter focusRange = new MinFloatParameter(2f, 0f);
    [InspectorName("散景半径"), Tooltip("散景核半径（像素，作用在降采样后的图上）")]
    public ClampedFloatParameter bokehRadius = new ClampedFloatParameter(4f, 1f, 10f);
    [InspectorName("过渡距离"), Tooltip("从清晰过渡到全糊的距离（米）")]
    public MinFloatParameter focusFalloff = new MinFloatParameter(8f, 0.01f);
    [InspectorName("模糊近景")]
    public BoolParameter blurNear = new BoolParameter(true);
    [InspectorName("模糊远景")]
    public BoolParameter blurFar = new BoolParameter(true);
    [InspectorName("显示遮罩")]
    public BoolParameter debugMaskView = new BoolParameter(false);
    [InspectorName("旋转")]
    public ClampedFloatParameter rotationAngle = new ClampedFloatParameter(0f, 0f, 3.14159f);
    [InspectorName("平滑最小值")]
    public ClampedFloatParameter smoothstepL = new ClampedFloatParameter(0.5f, 0f, 0.9999f);
    [InspectorName("平滑最大值")]
    public ClampedFloatParameter smoothstepH = new ClampedFloatParameter(1f, 0f, 1f);
    
    public bool IsActive()
    {
        return enableEffect.value && intensity.value > 0f;
    }

    public bool IsTileCompatible()
    {
        return false;
    }
}
