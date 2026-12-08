using System.Diagnostics;
using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 基于 <see cref="Stopwatch"/> 的系统时钟。
/// </summary>
public sealed class SystemClock : IClock
{
    /// <summary>单例。</summary>
    public static SystemClock Instance { get; } = new();

    /// <summary>Unix 纪元。</summary>
    private static readonly DateTime Epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <inheritdoc />
    public double UnixNow => (DateTime.UtcNow - Epoch).TotalSeconds;
}
