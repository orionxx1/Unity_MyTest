using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 体积 类定义 ————————————————————
public class RF_Default_Volume : VolumeComponent, IPostProcessComponent
{
    public BoolParameter IsEnabled = new BoolParameter(true);
    
    public FloatParameter FloatParameter = new ClampedFloatParameter(1f, 0f, 2f);
    public IntParameter IntParameter = new ClampedIntParameter(1, 1, 8);
    public ColorParameter ColorParameter = new ColorParameter(Color.white);

    public bool IsActive(){
        return active && IsEnabled.value;
    }

    public bool IsTileCompatible(){
        return false;
    }
}
