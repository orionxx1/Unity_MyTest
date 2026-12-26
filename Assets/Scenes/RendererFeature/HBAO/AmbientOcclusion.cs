using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace UnityEngine.Rendering.Universal
{
    [Serializable, VolumeComponentMenuForRenderPipeline("Post-processing/Ambient Occlusion", typeof(UniversalRenderPipeline))]
    public class AmbientOcclusion : VolumeComponent, IPostProcessComponent
    {
        [Tooltip("启用环境光遮蔽")]
        public BoolParameter Active = new BoolParameter(false);

        [Tooltip("使用分块 AO（Split AO），性能更好但需多 Pass")]
        public BoolParameter UseSplitAO = new BoolParameter(true);

        [Range(0, 10)]
        [Tooltip("AO 强度，对应 Shader 中 _Param.x")]
        public ClampedFloatParameter Intensity = new ClampedFloatParameter(4.0f, 0.0f, 10.0f);

        [Range(0.001f, 0.2f)]
        [Tooltip("采样半径，对应 Shader 中 _Param.y")]
        public ClampedFloatParameter Radius = new ClampedFloatParameter(0.08f, 0.001f, 0.2f);

        [Range(0.1f, 5f)]
        [Tooltip("距离衰减系数，与周围像素距离越远衰减越明显，对应 Shader 中 _Param.z")]
        public ClampedFloatParameter Atten = new ClampedFloatParameter(1.7f, 0.1f, 5f);

        [Range(0.0f, 0.3f)]
        [Tooltip("角度偏移 / Bias，对应 Shader 中 _Param.w")]
        public ClampedFloatParameter Bias = new ClampedFloatParameter(0.1f, 0.0f, 0.3f);

        [Range(0.0f, 5f)]
        [Tooltip("历史帧 Clamp 混合强度，对应 _AO_Params.w，0 表示最弱混合")]
        public ClampedFloatParameter BlurRadius = new ClampedFloatParameter(0.5f, 0.0f, 5f);

        [Range(1, 3)]
        [Tooltip("AO 纹理相对屏幕分辨率的下采样倍数（1=全分辨率）")]
        public ClampedIntParameter AOTextureSize = new ClampedIntParameter(2, 1, 3);

        [Range(5f, 1000)]
        [Tooltip("AO 影响的最大距离，对应 _AO_Params.y")]
        public ClampedFloatParameter AoDistance = new ClampedFloatParameter(50f, 5f, 1000f, true);

        // Stencil Mask 暂时失效
        [Tooltip("启用 Stencil Mask 剔除（需 _GlabalMaskTexture）")]
        public BoolParameter AOStencilCheck = new BoolParameter(false);

        [Tooltip("使用上一帧 AO 做时域重投影（Pass0 / AoCombine）")]
        public BoolParameter UsePreviousAO = new BoolParameter(true);

        public bool IsActive() => Active.value && Intensity.value > 0f;

        public bool IsTileCompatible() => false;
    }
}
