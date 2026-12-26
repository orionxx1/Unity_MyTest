using UnityEngine;

/// <summary>
/// 挂在主摄像机上：<see cref="RequestTeleport"/> 传送到 Target；<see cref="RequestRestoreOriginal"/> 还原至 Awake 时记录的世界坐标。<br/>
/// 转场效果由独立的 <see cref="TeleportTransitionEffect"/>（预制件）提供，通过序列化引用调用。<br/>
/// <see cref="ExecuteAlways"/>：未进入 Play 时也可在场景中通过勾选 bool 调试（编辑器下会写入 Undo）
/// </summary>
[ExecuteAlways]
public class TransitionToTheSpecifiedLocation : MonoBehaviour
{
    [SerializeField]
    Transform target;

    Vector3 _originalWorldPosition;
    Quaternion _originalWorldRotation;

    [Tooltip("置为 true 时触发一次传送；执行后自动变回 false")]
    public bool RequestTeleport;

    [Tooltip("置为 true 时将主相机恢复到进入场景时缓存的原始位置与旋转；执行后自动变回 false")]
    public bool RequestRestoreOriginal;

    [Header("转场")]
    [Tooltip("场景中的转场服务（TeleportTransitionEffect 预制件实例）；未指定则仅瞬移")]
    [SerializeField]
    TwistedTransition transitionEffect;

    [Tooltip("Play 模式下若已指定转场服务，则使用漩涡转场代替瞬移")]
    [SerializeField]
    bool useTransitionEffect = true;

    void Awake()
    {
        CacheOriginalWorldTransform();
    }

    void CacheOriginalWorldTransform()
    {
        _originalWorldPosition = transform.position;
        _originalWorldRotation = transform.rotation;
    }

    void Update()
    {
        if (RequestTeleport)
        {
            RequestTeleport = false;
            TeleportToTarget();
        }

        if (RequestRestoreOriginal)
        {
            RequestRestoreOriginal = false;
            RestoreToOriginal();
        }
    }

    /// <summary>
    /// 将本物体（摄像机）移动到目标的世界坐标位置，并采用目标的旋转
    /// </summary>
    public void TeleportToTarget()
    {
        if (target == null)
        {
            Debug.LogWarning($"{nameof(TransitionToTheSpecifiedLocation)}：未指定目标 Transform", this);
            return;
        }

        if (TryPlayTransition(() => ApplyWorldTransform(target.position, target.rotation)))
            return;

        ApplyWorldTransform(target.position, target.rotation);
    }

    bool TryPlayTransition(System.Action teleportAction)
    {
        if (!useTransitionEffect || !Application.isPlaying || transitionEffect == null)
            return false;

        transitionEffect.PlayTransition(teleportAction);
        return true;
    }

    /// <summary>
    /// 将本物体恢复到 <see cref="Awake"/> 时记录的世界位置与旋转
    /// </summary>
    public void RestoreToOriginal()
    {
        ApplyWorldTransform(_originalWorldPosition, _originalWorldRotation);
    }

    void ApplyWorldTransform(Vector3 worldPosition, Quaternion worldRotation)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.Undo.RecordObject(transform, "Transition To The Specified Location");
        }
#endif
        transform.SetPositionAndRotation(worldPosition, worldRotation);
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(transform);
        }
#endif
    }
}
