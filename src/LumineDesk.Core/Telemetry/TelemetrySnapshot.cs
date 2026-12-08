using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 界面和遮罩读取的不可变快照，热路径不感知界面。
/// </summary>
public sealed record TelemetrySnapshot
{
    /// <summary>每次更新加一，界面据此跳过未变化的快照。</summary>
    public required long Version { get; init; }

    /// <summary>会话信息，会话开始前为 null。</summary>
    public SessionInfo? Session { get; init; }

    /// <summary>会话开始的时刻（Unix 秒）。</summary>
    public double? SessionStartedUnix { get; init; }

    /// <summary>当前状态。</summary>
    public required AgentStatus Status { get; init; }

    /// <summary>进入当前状态的时刻（Unix 秒）。</summary>
    public required double StatusSinceUnix { get; init; }

    /// <summary>步数统计。</summary>
    public required StepCounters Counters { get; init; }

    /// <summary>各阶段耗时统计，没有样本的阶段不出现。</summary>
    public required IReadOnlyDictionary<TelemetryMetric, MetricSummary> Metrics { get; init; }

    /// <summary>最近 60 步的端到端耗时（毫秒），按时间顺序。</summary>
    public required IReadOnlyList<double> EndToEndHistory { get; init; }

    /// <summary>推理往返超过一批动作时长（200 ms）的比例。</summary>
    public double? InferenceOverBudget { get; init; }

    /// <summary>最近 10 秒的实际观察频率（次/秒）。</summary>
    public double? ObservationRateHz { get; init; }

    /// <summary>最近的上下文占用。</summary>
    public required ContextUsage Context { get; init; }

    /// <summary>最近的思考，最新的在前。</summary>
    public required IReadOnlyList<ThoughtEntry> Thoughts { get; init; }

    /// <summary>距上一次思考的步数，会话开始后还没有思考时从第一步算起。</summary>
    public int? StepsSinceThought { get; init; }

    /// <summary>正在执行的动作对应的观察序号。</summary>
    public int? CurrentActionIndex { get; init; }

    /// <summary>正在执行的动作（可读文本）。</summary>
    public string? CurrentAction { get; init; }

    /// <summary>正在执行的动作切片。</summary>
    public IReadOnlyList<ActionSlice>? CurrentSlices { get; init; }

    /// <summary>最近一次动作交接的结果和延长时长。</summary>
    public string? LastContinuity { get; init; }

    /// <summary>各交接结果的次数（adaptive 模式）。</summary>
    public required IReadOnlyDictionary<string, int> ContinuityReasons { get; init; }

    /// <summary>连续无效动作的次数。</summary>
    public int ConsecutiveInvalidActions { get; init; }

    /// <summary>各类暂停的累计次数和时长。</summary>
    public required IReadOnlyDictionary<AgentState, PauseStats> Pauses { get; init; }

    /// <summary>最近一次错误。</summary>
    public string? LastError { get; init; }

    /// <summary>步骤历史的会话代号。</summary>
    public long StepGeneration { get; init; }
}
