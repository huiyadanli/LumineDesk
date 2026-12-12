using System.Text;
using System.Text.Json.Nodes;
using LumineDesk.Core.Agent;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 汇总运行数据：接收循环的通知（在协调线程和动作线程上，只做少量计算），界面按需拉取不可变快照。
/// 只从记录中读取数值，不保留记录的引用。
/// </summary>
public sealed class TelemetryHub : IAgentMonitor
{
    /// <summary>保留的思考条数。</summary>
    public const int ThoughtCapacity = 20;

    /// <summary>一批动作的时长（毫秒），推理往返超过它时下一批会晚到。</summary>
    public const double BatchBudgetMs = 200;

    /// <summary>计算观察频率的时间窗（秒）。</summary>
    private const double RateWindowSeconds = 10;

    /// <summary>端到端折线图的点数。</summary>
    private const int HistoryPoints = 60;

    /// <summary>需要统计次数和时长的暂停状态。</summary>
    private static readonly AgentState[] PauseStates =
        [AgentState.UserTakeover, AgentState.Refocusing, AgentState.FocusLost, AgentState.RetryBackoff, AgentState.ContextReset];

    /// <summary>保护全部状态。</summary>
    private readonly object _lock = new();

    /// <summary>时钟。</summary>
    private readonly IClock _clock;

    /// <summary>各阶段耗时。</summary>
    private readonly Dictionary<TelemetryMetric, MetricWindow> _metrics = [];

    /// <summary>最近的思考，最新的在前。</summary>
    private readonly LinkedList<ThoughtEntry> _thoughts = new();

    /// <summary>交接结果计数。</summary>
    private readonly Dictionary<string, int> _continuity = new(StringComparer.Ordinal);

    /// <summary>已结束的暂停的累计值。</summary>
    private readonly Dictionary<AgentState, PauseStats> _pauses = [];

    /// <summary>最近收到记录的时刻（单调时钟），用于计算观察频率。</summary>
    private readonly Queue<double> _recordTimes = new();

    /// <summary>步骤历史。</summary>
    private readonly StepHistory _steps = new();

    /// <summary>快照版本。</summary>
    private long _version;

    /// <summary>会话信息。</summary>
    private SessionInfo? _session;

    /// <summary>会话开始时刻（Unix 秒和单调时钟）。</summary>
    private (double Unix, double Monotonic)? _sessionStarted;

    /// <summary>当前状态。</summary>
    private AgentStatus _status = new(AgentState.Stopped);

    /// <summary>进入当前状态的时刻（Unix 秒和单调时钟）。</summary>
    private (double Unix, double Monotonic) _statusSince;

    /// <summary>步数统计。</summary>
    private StepCounters _counters = new(0, 0, 0, 0, 0, 0, 0);

    /// <summary>上下文占用。</summary>
    private ContextUsage _context = new(null, null, null, null, null, null, null, null);

    /// <summary>距上次思考的步数。</summary>
    private int? _stepsSinceThought;

    /// <summary>正在执行的动作。</summary>
    private (int Index, string Text, IReadOnlyList<ActionSlice> Slices)? _action;

    /// <summary>最近一次交接结果。</summary>
    private string? _lastContinuity;

    /// <summary>连续无效动作次数。</summary>
    private int _consecutiveInvalid;

    /// <summary>最近一次错误。</summary>
    private string? _lastError;

    /// <summary>创建汇总器。</summary>
    public TelemetryHub(IClock clock)
    {
        _clock = clock;
        _statusSince = (clock.UnixNow, clock.Now);
    }

    /// <summary>新会话开始：清空上一次的数据。</summary>
    /// <param name="info">会话信息。</param>
    public void OnSessionStarted(SessionInfo info)
    {
        lock (_lock)
        {
            _session = info;
            _sessionStarted = (_clock.UnixNow, _clock.Now);
            _metrics.Clear();
            _thoughts.Clear();
            _continuity.Clear();
            _pauses.Clear();
            _recordTimes.Clear();
            _steps.Clear();
            _counters = new StepCounters(0, 0, 0, 0, 0, 0, 0);
            _context = new ContextUsage(null, null, info.MaxLen, null, info.ReasoningHistoryRounds, null, info.ActionWindowFrames, null);
            _stepsSinceThought = 0;
            _action = null;
            _lastContinuity = null;
            _consecutiveInvalid = 0;
            _lastError = null;
            _version++;
        }
    }

    /// <inheritdoc />
    public void OnStatus(AgentStatus status)
    {
        lock (_lock)
        {
            if (status.State != _status.State)
            {
                // 离开暂停状态时累计时长；进入时计数。
                var now = _clock.Now;
                if (PauseStates.Contains(_status.State))
                {
                    var stats = _pauses.GetValueOrDefault(_status.State) ?? new PauseStats(0, 0);
                    _pauses[_status.State] = stats with { TotalSeconds = stats.TotalSeconds + (now - _statusSince.Monotonic) };
                }

                if (PauseStates.Contains(status.State))
                {
                    var stats = _pauses.GetValueOrDefault(status.State) ?? new PauseStats(0, 0);
                    _pauses[status.State] = stats with { Count = stats.Count + 1 };
                }

                _statusSince = (_clock.UnixNow, now);
            }

            _status = status;
            if (status.State == AgentState.Failed && status.Message is not null)
            {
                _lastError = status.Message;
            }

            if (status.State is AgentState.Stopped or AgentState.Failed or AgentState.UserTakeover or AgentState.FocusLost)
            {
                _action = null;
            }

            _version++;
        }
    }

    /// <inheritdoc />
    public void OnActionStarted(int observationIndex, IReadOnlyList<ActionSlice> action)
    {
        var text = ActionFormatter.Format(action);
        lock (_lock)
        {
            _action = (observationIndex, text, action);
            _version++;
        }
    }

    /// <inheritdoc />
    public void OnSliceExecuted(double actualSeconds, double targetSeconds)
    {
        lock (_lock)
        {
            Add(TelemetryMetric.SliceDeviation, (actualSeconds - targetSeconds) * 1000);
        }
    }

    /// <inheritdoc />
    public void OnRecord(JsonObject record)
    {
        lock (_lock)
        {
            CountRecord(record);
            AddMetrics(record);
            UpdateContext(record);

            var now = _clock.Now;
            _recordTimes.Enqueue(now);
            TrimRecordTimes(now);

            var reasoning = record.GetBool("reasoning_emitted");
            var thought = record.GetString("thought");
            if (!string.IsNullOrEmpty(thought))
            {
                _thoughts.AddFirst(new ThoughtEntry(record.GetInt("observation_index") ?? -1, thought,
                    record.GetDouble("response_received_at_unix") ?? _clock.UnixNow));
                while (_thoughts.Count > ThoughtCapacity)
                {
                    _thoughts.RemoveLast();
                }
            }

            if (record.GetString("inference_status") == "completed")
            {
                _stepsSinceThought = reasoning ? 0 : (_stepsSinceThought ?? 0) + 1;
            }

            if (record.GetString("error") is { } error)
            {
                _lastError = error;
            }

            if (record.GetInt("consecutive_invalid_actions") is { } invalid)
            {
                _consecutiveInvalid = invalid;
            }

            string? continuityReason = null;
            if (record["action_continuity"] is JsonObject continuity && continuity.GetString("reason") is { } reason)
            {
                continuityReason = reason;
                _continuity[reason] = _continuity.GetValueOrDefault(reason) + 1;
                _lastContinuity = continuity["extension"] is JsonObject extension && extension.GetDouble("duration_ms") is { } held
                    ? $"{reason}（保持 {held:F0} ms）"
                    : reason;
            }

            _steps.Add(ToStepRow(record, continuityReason));
            _version++;
        }
    }

    /// <summary>当前快照。</summary>
    public TelemetrySnapshot Snapshot()
    {
        lock (_lock)
        {
            var now = _clock.Now;
            var metrics = new Dictionary<TelemetryMetric, MetricSummary>();
            foreach (var (metric, window) in _metrics)
            {
                if (window.Summarize() is { } summary)
                {
                    metrics[metric] = summary;
                }
            }

            // 暂停统计加上正在进行的一次。
            var pauses = new Dictionary<AgentState, PauseStats>(_pauses);
            if (PauseStates.Contains(_status.State) && pauses.TryGetValue(_status.State, out var current))
            {
                pauses[_status.State] = current with { TotalSeconds = current.TotalSeconds + (now - _statusSince.Monotonic) };
            }

            TrimRecordTimes(now);
            double? rate = null;
            if (_sessionStarted is { } started && _status.State is not (AgentState.Stopped or AgentState.Failed))
            {
                var window = Math.Min(RateWindowSeconds, now - started.Monotonic);
                rate = window > 0.5 ? _recordTimes.Count / window : null;
            }

            return new TelemetrySnapshot
            {
                Version = _version,
                Session = _session,
                SessionStartedUnix = _sessionStarted?.Unix,
                Status = _status,
                StatusSinceUnix = _statusSince.Unix,
                Counters = _counters,
                Metrics = metrics,
                EndToEndHistory = _metrics.TryGetValue(TelemetryMetric.EndToEnd, out var endToEnd) ? endToEnd.Recent(HistoryPoints) : [],
                InferenceOverBudget = _metrics.GetValueOrDefault(TelemetryMetric.Inference)?.FractionAbove(BatchBudgetMs),
                ObservationRateHz = rate,
                Context = _context,
                Thoughts = _thoughts.ToArray(),
                StepsSinceThought = _stepsSinceThought,
                CurrentActionIndex = _action?.Index,
                CurrentAction = _action?.Text,
                CurrentSlices = _action?.Slices,
                LastContinuity = _lastContinuity,
                ContinuityReasons = new Dictionary<string, int>(_continuity, StringComparer.Ordinal),
                ConsecutiveInvalidActions = _consecutiveInvalid,
                Pauses = pauses,
                LastError = _lastError,
                StepGeneration = _steps.Generation,
            };
        }
    }

    /// <summary>读取序号大于 <paramref name="after"/> 的步骤摘要。</summary>
    /// <param name="after">已读到的序号。</param>
    /// <param name="latest">最新的序号。</param>
    /// <param name="generation">会话代号，与上次不同时界面应清空已显示的行。</param>
    public IReadOnlyList<StepRow> ReadStepsAfter(long after, out long latest, out long generation)
    {
        lock (_lock)
        {
            generation = _steps.Generation;
            return _steps.ReadAfter(after, out latest);
        }
    }

    /// <summary>会话结束时的耗时汇总（每阶段一行：P50 / P95 / Max）。</summary>
    public string FormatSummary()
    {
        var snapshot = Snapshot();
        var builder = new StringBuilder();
        var counters = snapshot.Counters;
        builder.Append($"Steps {counters.Steps}, executed {counters.Executed}, reasoning {counters.ReasoningRounds}, " +
                       $"errors {counters.InferenceErrors}, discarded {counters.Discarded}, context resets {counters.ContextResets}");
        foreach (var (metric, summary) in snapshot.Metrics.OrderBy(pair => pair.Key))
        {
            builder.AppendLine().Append($"  {metric,-15} p50 {summary.P50,8:F1} ms  p95 {summary.P95,8:F1} ms  " +
                                        $"max {summary.Max,8:F1} ms  (n={summary.Count})");
        }

        foreach (var (state, pause) in snapshot.Pauses.OrderBy(pair => pair.Key))
        {
            builder.AppendLine().Append($"  {state,-15} {pause.Count} times, {pause.TotalSeconds:F1} s");
        }

        return builder.ToString();
    }

    /// <summary>去掉时间窗之外的记录时刻。</summary>
    private void TrimRecordTimes(double now)
    {
        while (_recordTimes.Count > 0 && now - _recordTimes.Peek() > RateWindowSeconds)
        {
            _recordTimes.Dequeue();
        }
    }

    /// <summary>按动作状态计数。</summary>
    private void CountRecord(JsonObject record)
    {
        var status = record.GetString("action_status");
        _counters = _counters with
        {
            Steps = _counters.Steps + 1,
            Executed = _counters.Executed + (status == "executed" ? 1 : 0),
            ReasoningRounds = _counters.ReasoningRounds + (record.GetBool("reasoning_emitted") ? 1 : 0),
            InferenceErrors = _counters.InferenceErrors + (status is "inference_error" or "empty_action" ? 1 : 0),
            Discarded = _counters.Discarded + (status == "discarded" ? 1 : 0),
            Cancelled = _counters.Cancelled + (status == "cancelled" ? 1 : 0),
            ContextResets = _counters.ContextResets + (record.GetString("context_recovery_status") == "completed" ? 1 : 0),
        };
    }

    /// <summary>取出各阶段耗时。</summary>
    private void AddMetrics(JsonObject record)
    {
        var transport = record["transport_timing"] as JsonObject;
        var serverTiming = transport?["server_timing"] as JsonObject;
        var usage = record["server_usage"] as JsonObject;

        Add(TelemetryMetric.CaptureBeforePublish, record.GetDouble("capture_before_publish_ms"));
        Add(TelemetryMetric.CaptureGpuCopySubmit, record.GetDouble("capture_gpu_copy_submit_ms"));
        Add(TelemetryMetric.CaptureMapWait, record.GetDouble("capture_map_wait_ms"));
        Add(TelemetryMetric.CaptureCpuCopy, record.GetDouble("capture_cpu_copy_ms"));
        Add(TelemetryMetric.ObservationSourceAge, record.GetDouble("observation_source_age_ms"));
        Add(TelemetryMetric.ObservationAge, record.GetDouble("observation_age_ms"));
        Add(TelemetryMetric.FrameResize, record.GetDouble("frame_resize_ms"));
        Add(TelemetryMetric.FrameEncode, record.GetDouble("frame_encode_ms"));
        Add(TelemetryMetric.RequestEncode, transport?.GetDouble("request_json_encode_ms"));
        Add(TelemetryMetric.ResponseDecode, transport?.GetDouble("response_json_decode_ms"));
        Add(TelemetryMetric.ServerTotal, serverTiming?.GetDouble("server_total_ms"));
        Add(TelemetryMetric.ModelLatency, usage?.GetDouble("_latency_ms"));
        Add(TelemetryMetric.GpuWall, usage?.GetDouble("_gpu_wall_ms"));

        var inference = Inference(record);
        Add(TelemetryMetric.Inference, inference);
        if (inference is { } total && serverTiming?.GetDouble("server_total_ms") is { } server)
        {
            Add(TelemetryMetric.Network, Math.Max(0, total - server));
        }

        if (record.GetString("action_status") != "executed")
        {
            return;
        }

        Add(TelemetryMetric.ActionSlices, record.GetDouble("action_slices_duration_ms"));
        Add(TelemetryMetric.ActionOverrun, record.GetDouble("action_overrun_ms"));
        if (record.GetDouble("action_started_at_unix") is { } started)
        {
            if (record.GetDouble("response_received_at_unix") is { } received)
            {
                Add(TelemetryMetric.QueueWait, Math.Max(0, (started - received) * 1000));
            }

            Add(TelemetryMetric.EndToEnd, EndToEnd(record));
        }
    }

    /// <summary>成功推理的往返耗时。</summary>
    private static double? Inference(JsonObject record) =>
        record.GetString("inference_status") == "completed" ? record.GetDouble("inference_latency_ms") : null;

    /// <summary>截图到动作开始的耗时。</summary>
    private static double? EndToEnd(JsonObject record) =>
        record.GetDouble("action_started_at_unix") is { } started && record.GetDouble("observation_captured_at_unix") is { } captured
            ? (started - captured) * 1000
            : null;

    /// <summary>生成步骤摘要。</summary>
    private StepRow ToStepRow(JsonObject record, string? continuityReason)
    {
        var slices = ActionFormatter.FromJson(record["action_string"]);
        var serverTiming = (record["transport_timing"] as JsonObject)?["server_timing"] as JsonObject;
        var tokens = (record["server_usage"] as JsonObject)?["usage"] as JsonObject;
        return new StepRow(
            _steps.NextSequence,
            record.GetInt("observation_index") ?? -1,
            record.GetDouble("response_received_at_unix"),
            record.GetString("action_status") ?? record.GetString("inference_status") ?? "recorded",
            Inference(record),
            record.GetString("action_status") == "executed" ? EndToEnd(record) : null,
            serverTiming?.GetDouble("server_total_ms"),
            record.GetDouble("observation_age_ms"),
            tokens?.GetInt("prompt_tokens"),
            record.GetBool("reasoning_emitted"),
            record.GetString("thought") ?? string.Empty,
            slices is null ? record["action_string"]?.ToJsonString() ?? string.Empty : ActionFormatter.Format(slices),
            continuityReason,
            record.GetString("error"));
    }

    /// <summary>更新上下文占用。</summary>
    private void UpdateContext(JsonObject record)
    {
        if (record["server_usage"] is not JsonObject usage)
        {
            return;
        }

        var tokens = usage["usage"] as JsonObject;
        var reasoning = record["reasoning_context"] as JsonObject;
        _context = _context with
        {
            PromptTokens = tokens?.GetInt("prompt_tokens") ?? _context.PromptTokens,
            CompletionTokens = tokens?.GetInt("completion_tokens") ?? _context.CompletionTokens,
            FinishReason = usage.GetString("finish_reason") ?? _context.FinishReason,
            HistoryRounds = record["reasoning_history"] is JsonArray history ? history.Count : _context.HistoryRounds,
            HistoryRoundLimit = reasoning?.GetInt("reasoning_history_rounds") ?? _context.HistoryRoundLimit,
            ActionFrames = reasoning?.GetInt("action_frames_before_current") ?? _context.ActionFrames,
            ActionWindowFrames = reasoning?.GetInt("action_window_frames") ?? _context.ActionWindowFrames,
        };
    }

    /// <summary>加入一个样本。切片偏差的窗口更大（约 20 秒的切片）。</summary>
    private void Add(TelemetryMetric metric, double? value)
    {
        if (value is not { } number)
        {
            return;
        }

        if (!_metrics.TryGetValue(metric, out var window))
        {
            window = new MetricWindow(metric == TelemetryMetric.SliceDeviation ? 600 : 200);
            _metrics[metric] = window;
        }

        window.Add(number);
    }
}
