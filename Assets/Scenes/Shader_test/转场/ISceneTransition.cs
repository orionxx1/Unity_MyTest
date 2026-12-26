using System;

/// <summary>
/// 场景转场服务接口。可由传送、剧情、交互等任意系统调用。
/// </summary>
public interface ISceneTransition
{
    bool IsTransitioning { get; }

    /// <summary>
    /// 开始转场：截屏 A → <paramref name="onMidTransition"/> → 扭曲/淡出 → <paramref name="onComplete"/>
    /// </summary>
    /// <param name="onMidTransition">画面 A 截屏完成后执行（例如移动相机）</param>
    /// <param name="onComplete">转场动画全部结束后执行 </param>
    /// <param name="onCaptured">画面 A 截屏完成、尚未执行中段回调时触发（可选） </param>
    void Play(Action onMidTransition, Action onComplete = null, Action onCaptured = null);

    void Cancel();
}
