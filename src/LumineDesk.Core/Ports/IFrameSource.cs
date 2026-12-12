namespace LumineDesk.Core.Ports;

/// <summary>
/// 截图器（Platform 实现）。后台持续采集，只保留最新一帧。
/// </summary>
public interface IFrameSource : IDisposable
{
    /// <summary>租借最新一帧，还没有帧时返回 null。</summary>
    IFrameLease? TryAcquireLatest();

    /// <summary>最新一帧的序号，还没有帧时为 0。</summary>
    long LatestFrameId { get; }

    /// <summary>采集失败的原因，正常时为 null。</summary>
    Exception? Error { get; }

    /// <summary>采集是否已关闭（如目标窗口关闭）。</summary>
    bool IsClosed { get; }
}
