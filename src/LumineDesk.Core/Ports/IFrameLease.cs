namespace LumineDesk.Core.Ports;

/// <summary>
/// 租借的一帧画面（游戏客户区）。Core 不访问像素，只把它交给 <see cref="IFrameEncoder"/>；用完必须释放。
/// </summary>
public interface IFrameLease : IDisposable
{
    /// <summary>帧序号，单调递增。</summary>
    long FrameId { get; }

    /// <summary>采集时刻（单调时间，秒）。</summary>
    double CapturedAt { get; }

    /// <summary>采集时刻（Unix 时间，秒）。</summary>
    double CapturedAtUnix { get; }

    /// <summary>真实截图的阶段计时；不提供计时的帧（如模拟画面）为 null。</summary>
    FrameCaptureTiming? CaptureTiming => null;

    /// <summary>宽度（像素）。</summary>
    int Width { get; }

    /// <summary>高度（像素）。</summary>
    int Height { get; }
}
