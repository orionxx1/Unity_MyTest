using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways]
public class ShallowWater : MonoBehaviour
{
    public static ShallowWater Instance { get; private set; }

    [Header("基础设置")]
    public float Distance2Render = 3f;  // 移动多少距离更新一次中心
    public int OrthographicSize = 7;    // 减少范围提高性能
    public int FarClipPlane = 20;
    public float HeightClip = 0.5f;     // 物体位置高度超过一定值，不执行

    [Header("场景引用")]
    //public Transform WaterTarget;                       // 水面中心跟随的目标
    public Renderer InteractionTarget;                  // 建议：多个物体使用 LayerMask

    [HideInInspector] public bool IsDeviceSupports { get; private set; }
    [HideInInspector] public bool IsRenderActive { get; private set; }


    private void OnEnable()
    {
        Instance = this;
        IsRenderActive = false;
        if (Instance != null)
            InitializeSystem();
    }

    private void OnDisable()
    {
        IsRenderActive = false;
        if (Instance == this)
            Instance = null;
    }

    private void LateUpdate()
    {
        EvaluateRenderState();
    }

    // 获取实例
    public static void ResetInstance(ShallowWater ins)
    {
        Instance = ins;
        Instance.IsRenderActive = false;
        if (Instance != null)
            Instance.InitializeSystem();
    }

    // 初始化检测
    private void InitializeSystem()
    {
        IsDeviceSupports = true;
        if (!SystemInfo.supportsComputeShaders)
        {
            IsDeviceSupports = false;
            enabled = false;
            //Debug.LogError("[ShallowWater] 当前设备不支持 Compute Shader，水面交互功能已停用。");
            return;
        }

        if (InteractionTarget == null)
        {
            IsDeviceSupports = false;
            enabled = false;
            return;
        }
    }

    // 时时检测
    private void EvaluateRenderState()
    {
        IsRenderActive = false;

        if (InteractionTarget.enabled && InteractionTarget.gameObject.activeInHierarchy && isActiveAndEnabled)
            IsRenderActive = true;

        // 高于海水时关闭
        if (InteractionTarget.transform.position.y > HeightClip)
            IsRenderActive = false;
    }
}