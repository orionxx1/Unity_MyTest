using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public enum KuwaharaMode { Classic, Generalized, Anisotropic }

[Serializable]
public sealed class KuwaharaModeParameter : VolumeParameter<KuwaharaMode>
{
    public KuwaharaModeParameter(KuwaharaMode value, bool overrideState = false) : base(value, overrideState) { }
}

[Serializable, VolumeComponentMenu("Custom/Kuwahara Filter")]
public sealed class KuwaharaVolume : VolumeComponent, IPostProcessComponent
{
    public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);
    public KuwaharaModeParameter mode = new KuwaharaModeParameter(KuwaharaMode.Classic);
    [Tooltip("经典模式按半径采样，广义和各向异性模式使用此值的一半作为半径。")]
    public ClampedIntParameter kernelSize = new ClampedIntParameter(4, 1, 20);
    public ClampedIntParameter passes = new ClampedIntParameter(1, 1, 4);
    [Tooltip("宽高减半后滤波，再双线性放大。核大小按低分辨率像素计，相同设置下笔触会更粗。")]
    public BoolParameter halfResolution = new BoolParameter(false);

    [Header("Classic")]
    public BoolParameter animateKernelSize = new BoolParameter(false);
    public ClampedIntParameter minKernelSize = new ClampedIntParameter(1, 1, 20);
    public ClampedFloatParameter sizeAnimationSpeed = new ClampedFloatParameter(1f, 0.1f, 5f);
    public ClampedFloatParameter noiseFrequency = new ClampedFloatParameter(10f, 0f, 30f);

    [Header("Generalized / Anisotropic")]
    [Tooltip("交错读取中心和同行列奇偶性相同的样本，减少取色。细线和运动边缘可能出现颗粒。")]
    public BoolParameter sparseSampling = new BoolParameter(false);
    [Tooltip("保留选中的采样位置，对侧扇区复用方向权重。关闭可与逐点计算对比。")]
    public BoolParameter symmetricWeights = new BoolParameter(false);

    public ClampedFloatParameter sharpness = new ClampedFloatParameter(8f, 1f, 18f);
    public ClampedFloatParameter hardness = new ClampedFloatParameter(8f, 1f, 100f);
    public ClampedFloatParameter zeroCrossing = new ClampedFloatParameter(0.58f, 0.01f, 2f);
    public BoolParameter useZeta = new BoolParameter(false);
    public ClampedFloatParameter zeta = new ClampedFloatParameter(1f, 0.01f, 3f);

    [Header("Anisotropic")]
    public ClampedFloatParameter alpha = new ClampedFloatParameter(1f, 0.01f, 2f);

    public bool IsActive() => active && intensity.value > 0f;
    public bool IsTileCompatible() => false;
}
