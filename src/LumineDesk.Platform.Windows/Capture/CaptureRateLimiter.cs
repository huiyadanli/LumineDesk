namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 按累计 deadline 选择截图帧，保持原节拍；回调迟到时跳过已错过的时隙，不补帧。
/// 调用方保证串行使用，只有成功发布帧才推进节拍。
/// </summary>
internal sealed class CaptureRateLimiter
{
    /// <summary>目标处理间隔，单位与调用方时间戳相同。</summary>
    private readonly long _interval;

    /// <summary>允许回调比 deadline 提前的刻度数，用于吸收同刷新率下的轻微抖动。</summary>
    private readonly long _tolerance;

    /// <summary>下一个处理时隙；首帧不等待。</summary>
    private long? _next;

    /// <summary>创建限频器，提前容差必须小于处理间隔。</summary>
    public CaptureRateLimiter(long interval, long tolerance)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(interval);
        ArgumentOutOfRangeException.ThrowIfNegative(tolerance);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(tolerance, interval);
        _interval = interval;
        _tolerance = tolerance;
    }

    /// <summary>当前回调是否已到处理时隙；检查本身不消耗时隙。</summary>
    public bool IsDue(long timestamp) => _next is not { } next || timestamp >= next - _tolerance;

    /// <summary>成功处理一帧后，按回调开始时间跳到下一个未来时隙，保留累计节拍。</summary>
    public void MarkCaptured(long timestamp)
    {
        if (_next is not { } next)
        {
            _next = timestamp + _interval;
            return;
        }

        // 迟到也从原 deadline 推进，不能每次重置为 timestamp + interval，否则会被刷新率量化降频。
        var intervals = Math.Max(1, (timestamp + _tolerance - next) / _interval + 1);
        _next = next + intervals * _interval;
    }
}
