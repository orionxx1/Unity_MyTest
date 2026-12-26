using UnityEngine;
using UnityEngine.TestTools;

public class CircularMotion : MonoBehaviour
{
    [Header("运动参数")]
    [Tooltip("圆周运动的半径")]
    public float radius = 5f;

    [Tooltip("运动速度（角度/秒）")]
    public float speed = 45f;

    [Header("其他设置")]
    [Tooltip("运动")]
    public bool autoStart = true;

    [Tooltip("起始角度（度）")]
    public float startAngle = 0f;

    // 当前角度（弧度）
    private float currentAngle;
    // 左右移动的时间参数
    private float moveTime;

    void Start()
    {
        // 将起始角度转换为弧度
        currentAngle = startAngle * Mathf.Deg2Rad;

        // 根据起始角度设置初始位置
        UpdatePosition();

        // 如果设置了自动开始，开始运动
        if (autoStart)
        {
            StartMotion();
        }
    }

    void Update()
    {
        if (!autoStart)
            return;

        // 更新角度（每秒增加的角度转换为弧度）
        currentAngle += speed * Mathf.Deg2Rad * Time.deltaTime;

        // 保持角度在 0-2π 范围内
        if (currentAngle > Mathf.PI * 2)
        {
            currentAngle -= Mathf.PI * 2;
        }

        // 更新位置
        UpdatePosition();
    }

    void UpdatePosition()
    {
        // 使用三角函数计算圆周运动的位置
        // x = r * cos(θ), z = r * sin(θ) （在XZ平面运动）
        float x = radius * Mathf.Cos(currentAngle);
        float z = radius * Mathf.Sin(currentAngle);

        // 保持物体原有高度不变
        float y = transform.position.y;

        // 设置新位置
        transform.position = new Vector3(x, y, z);

        // 可选：让物体面向圆心（世界原点）
        // transform.LookAt(Vector3.zero);
    }

    // 公共方法：开始/停止运动
    public void StartMotion()
    {
        enabled = true;
    }


    /// <summary>
    /// 左右来回移动的方法
    /// </summary>
    /// <param name="useLocalSpace">是否使用本地坐标系（相对于父物体）</param>
    public void MoveLeftRight(bool useLocalSpace = false)
    {
        // 更新移动时间
        moveTime += Time.deltaTime * speed;

        // 使用正弦函数计算左右移动的偏移量
        float offsetX = Mathf.Sin(moveTime) * speed;

        if (useLocalSpace)
        {
            // 在本地坐标系中移动
            Vector3 localPos = transform.localPosition;
            localPos.x = offsetX;
            transform.localPosition = localPos;
        }
        else
        {
            // 在世界坐标系中移动
            Vector3 worldPos = transform.position;
            worldPos.x = offsetX;
            transform.position = worldPos;
        }
    }
}