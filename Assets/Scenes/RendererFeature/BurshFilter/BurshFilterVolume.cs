using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[System.Serializable]
public sealed class KeyCodeParameter : VolumeParameter<KeyCode>
{
    public KeyCodeParameter(KeyCode value, bool overrideState = false)
        : base(value, overrideState) { }
}

[System.Serializable]
[VolumeComponentMenu("Custom/Bursh Filter")]
public class BurshFilterVolume : VolumeComponent, IPostProcessComponent
{
    [InspectorName("启用")]
    public BoolParameter IsEnabled = new BoolParameter(false);

    [InspectorName("触发按键"), Tooltip("按一下变黑，再按一下复原")]
    public KeyCodeParameter toggleKey = new KeyCodeParameter(KeyCode.B);

    [InspectorName("变黑时长"), Tooltip("从原画面过渡到黑屏的时间（秒）")]
    public MinFloatParameter fadeToBlackDuration = new MinFloatParameter(2f, 0f);

    [InspectorName("恢复时长"), Tooltip("从黑屏过渡回原画面的时间（秒）")]
    public MinFloatParameter fadeBackDuration = new MinFloatParameter(2f, 0f);

    [InspectorName("平滑过渡")]
    public BoolParameter useSmoothStep = new BoolParameter(true);

    public bool IsActive()
    {
        return active && IsEnabled.value;
    }

    public bool IsTileCompatible()
    {
        return false;
    }
}
