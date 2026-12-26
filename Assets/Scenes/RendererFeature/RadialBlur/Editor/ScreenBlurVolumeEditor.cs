using UnityEditor;
using UnityEditor.Rendering;

[CustomEditor(typeof(ScreenBlurVolume))]
sealed class ScreenBlurVolumeEditor : VolumeComponentEditor
{
    SerializedDataParameter m_EnableEffect;
    SerializedDataParameter m_Downsample;
    SerializedDataParameter m_KernelSize;
    SerializedDataParameter m_Distance;
    SerializedDataParameter m_Intensity;
    SerializedDataParameter m_Mode;

    SerializedDataParameter m_FocusDistance;
    SerializedDataParameter m_FocusRange;
    SerializedDataParameter m_BokehRadius;
    SerializedDataParameter m_FocusFalloff;
    SerializedDataParameter m_BlurNear;
    SerializedDataParameter m_BlurFar;

    SerializedDataParameter m_DebugMaskView;
    SerializedDataParameter m_RotationAngle;
    SerializedDataParameter m_SmoothstepL;
    SerializedDataParameter m_SmoothstepH;

    public override void OnEnable()
    {
        var o = new PropertyFetcher<ScreenBlurVolume>(serializedObject);

        m_EnableEffect = Unpack(o.Find(x => x.enableEffect));
        m_Downsample = Unpack(o.Find(x => x.downsample));
        m_KernelSize = Unpack(o.Find(x => x.kernelSize));
        m_Distance = Unpack(o.Find(x => x.distance));
        m_Intensity = Unpack(o.Find(x => x.intensity));
        m_Mode = Unpack(o.Find(x => x.mode));

        m_FocusDistance = Unpack(o.Find(x => x.focusDistance));
        m_FocusRange = Unpack(o.Find(x => x.focusRange));
        m_BokehRadius = Unpack(o.Find(x => x.bokehRadius));
        m_FocusFalloff = Unpack(o.Find(x => x.focusFalloff));
        m_BlurNear = Unpack(o.Find(x => x.blurNear));
        m_BlurFar = Unpack(o.Find(x => x.blurFar));

        m_DebugMaskView = Unpack(o.Find(x => x.debugMaskView));
        m_RotationAngle = Unpack(o.Find(x => x.rotationAngle));
        m_SmoothstepL = Unpack(o.Find(x => x.smoothstepL));
        m_SmoothstepH = Unpack(o.Find(x => x.smoothstepH));
    }

    public override void OnInspectorGUI()
    {
        PropertyField(m_EnableEffect);
        PropertyField(m_Downsample);
        PropertyField(m_KernelSize);
        PropertyField(m_Distance);
        PropertyField(m_Intensity);
        PropertyField(m_Mode);

        var mode = (ScreenBlurMode)m_Mode.value.intValue;
        switch (mode)
        {
            case ScreenBlurMode.CenterClear:
                PropertyField(m_DebugMaskView);
                PropertyField(m_RotationAngle);
                PropertyField(m_SmoothstepL);
                PropertyField(m_SmoothstepH);
                break;
            case ScreenBlurMode.DepthOfFieldHQ:
                PropertyField(m_FocusDistance);
                PropertyField(m_FocusRange);
                PropertyField(m_FocusFalloff);
                PropertyField(m_BlurNear);
                PropertyField(m_BlurFar);
                PropertyField(m_DebugMaskView);
                break;
            case ScreenBlurMode.DepthOfFieldBokeh:
                PropertyField(m_FocusDistance);
                PropertyField(m_FocusRange);
                PropertyField(m_BokehRadius);
                PropertyField(m_DebugMaskView);
                break;
        }
    }
}
