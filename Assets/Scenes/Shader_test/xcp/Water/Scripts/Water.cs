using System.Collections.Generic;
using UnityEngine;

[ExecuteInEditMode]
public class Water : MonoBehaviour
{
    public Gradient AbsorptionRamp = new Gradient() { colorKeys = new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.blue, 0.15f), new GradientColorKey(new Color(0.0f, 0.0f, 0.5f), 0.75f), new GradientColorKey(Color.black, 1.0f) } };
    public Gradient ScatterRamp = new Gradient() { colorKeys = new GradientColorKey[] { new GradientColorKey(Color.black, 0f), new GradientColorKey(Color.cyan, 1f) } };
    public Gradient SideAbsorptionRamp = new Gradient() { colorKeys = new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.blue, 0.15f), new GradientColorKey(new Color(0.0f, 0.0f, 0.5f), 0.75f), new GradientColorKey(Color.black, 1.0f) } };
    public Gradient SideScatterRamp = new Gradient() { colorKeys = new GradientColorKey[] { new GradientColorKey(Color.black, 0f), new GradientColorKey(Color.cyan, 1f) } };
    public Transform WaterFakeLight;
    public List<Wave> Waves = new List<Wave>();

    private Texture2D generatedRampTexture;
    private Vector4[] waveData = new Vector4[MAX_WAVE_COUNT];
    private Renderer targetRenderer;
    private MaterialPropertyBlock propertyBlock;

    private int TexturePropertyName = Shader.PropertyToID("_RampTexture");
    static int mID_WaveData = Shader.PropertyToID("waveData");
    static int mID_WaveCount = Shader.PropertyToID("_WaveCount");
    static int mID_MaxWaveHeight = Shader.PropertyToID("_MaxWaveHeight");
    static int mID_FakeLightDir = Shader.PropertyToID("_FakeLightDir");

    private const int MAX_WAVE_COUNT = 8;

    [System.Serializable]
    public struct Wave
    {
        public float steepness;
        public float direction;
        public float wavelength;

        public Wave(float steepness, float dir, float length)
        {
            this.steepness = steepness;
            direction = dir;
            wavelength = length;
        }
    }

    void OnEnable()
    {
        targetRenderer = GetComponent<Renderer>();
        if (targetRenderer == null)
        {
            Debug.LogError("该脚本必须挂载在有Renderer组件的物体上！");
            return;
        }

        ApplyData();
    }

#if UNITY_EDITOR
    Vector3 preFakeLightDir = Vector3.zero;
    private void Update()
    {
        Vector3 currentFakeLightDir = WaterFakeLight != null ? -WaterFakeLight.forward : Vector3.zero;
        if(currentFakeLightDir != preFakeLightDir)
        {
            if (propertyBlock == null)
                propertyBlock = new MaterialPropertyBlock();

            targetRenderer.GetPropertyBlock(propertyBlock);
            SetFakeLight();
            targetRenderer.SetPropertyBlock(propertyBlock);
            preFakeLightDir = currentFakeLightDir;
        }
    }
#endif

    void OnValidate()
    {
        ApplyData();
    }

    private void ApplyData()
    {
        if (targetRenderer == null) return;

        if(propertyBlock == null)
            propertyBlock = new MaterialPropertyBlock();
        propertyBlock.Clear();
        targetRenderer.GetPropertyBlock(propertyBlock);

        GenerateAndApplyRamp();
        SetWave();
        SetFakeLight();
        targetRenderer.SetPropertyBlock(propertyBlock);
    }

    private void GenerateAndApplyRamp()
    {
        if (generatedRampTexture == null)
        {
            generatedRampTexture = new Texture2D(128, 4, TextureFormat.RGBA32, false);
            generatedRampTexture.name = "AbsorptionScatter_Ramp";
            generatedRampTexture.wrapMode = TextureWrapMode.Clamp;
            generatedRampTexture.filterMode = FilterMode.Bilinear;
        }

        for (int x = 0; x < 128; x++)
        {
            float t = x / 127.0f;
            generatedRampTexture.SetPixel(x, 0, AbsorptionRamp.Evaluate(t));
            generatedRampTexture.SetPixel(x, 1, ScatterRamp.Evaluate(t));
            generatedRampTexture.SetPixel(x, 2, SideAbsorptionRamp.Evaluate(t));
            generatedRampTexture.SetPixel(x, 3, SideScatterRamp.Evaluate(t));
        }
        generatedRampTexture.Apply();
        propertyBlock.SetTexture(TexturePropertyName, generatedRampTexture);
    }

    void SetWave()
    {
        for (var i = 0; i < MAX_WAVE_COUNT && i < Waves.Count; i++)
        {
            float dir = Mathf.Deg2Rad * Waves[i].direction;
            waveData[i] = new Vector4(Mathf.Sin(dir), Mathf.Cos(dir), Mathf.Max(Waves[i].steepness * 0.1f, 0.01f), Mathf.Max(Waves[i].wavelength, 0.1f));
        }

        float maxWaveHeight = 0f;
        foreach (var wave in Waves)
        {
            float heigth = 0.1f * wave.steepness / (Mathf.PI * 2 / wave.wavelength);
            maxWaveHeight += heigth;
        }

        propertyBlock.SetVectorArray(mID_WaveData, waveData);
        propertyBlock.SetInt(mID_WaveCount, Mathf.Min(MAX_WAVE_COUNT, Waves.Count));
        propertyBlock.SetFloat(mID_MaxWaveHeight, maxWaveHeight);
    }

    void SetFakeLight()
    {
        if(WaterFakeLight != null)
        {
            Vector3 lightDir = -WaterFakeLight.forward;
            propertyBlock.SetVector(mID_FakeLightDir, new Vector4(lightDir.x, lightDir.y, lightDir.z, 1.0f));
        }
        else
        {
            propertyBlock.SetVector(mID_FakeLightDir, Vector4.zero);
        }
    }
}