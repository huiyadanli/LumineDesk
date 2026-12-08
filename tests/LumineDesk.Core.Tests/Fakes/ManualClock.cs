using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Tests.Fakes;

/// <summary>手动推进的时钟，用于纯逻辑测试。</summary>
public sealed class ManualClock : IClock
{
    /// <inheritdoc />
    public double Now { get; set; } = 1000.0;

    /// <inheritdoc />
    public double UnixNow => 1_700_000_000.0 + Now;

    /// <summary>推进时间。</summary>
    public void Advance(double seconds) => Now += seconds;
}
