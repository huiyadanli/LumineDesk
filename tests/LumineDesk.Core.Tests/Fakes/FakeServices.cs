using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using LumineDesk.Core.Agent;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.Core.Tests.Fakes;

/// <summary>用普通等待实现的高精度等待。</summary>
public sealed class FakeWaiter : IPreciseWaiter
{
    /// <inheritdoc />
    public bool Wait(double seconds, CancellationToken stop) => stop.WaitHandle.WaitOne(TimeSpan.FromSeconds(seconds));

    /// <inheritdoc />
    public void Dispose()
    {
    }
}

/// <summary>可编程的人手接管信号。</summary>
public sealed class FakeTakeover : IUserTakeoverSignal
{
    /// <summary>是否暂停。</summary>
    public volatile bool Paused;

    /// <inheritdoc />
    public bool IsPaused => Paused;

    /// <inheritdoc />
    public double PauseSeconds => 0.75;
}

/// <summary>内存中的执行日志。</summary>
public sealed class MemoryRunLog : IRunLog
{
    /// <summary>已提交的记录。</summary>
    public List<(JsonObject Record, int Step, int? ActionIndex)> Records { get; } = [];

    /// <summary>服务端配置记录。</summary>
    public List<JsonObject> ServerConfigs { get; } = [];

    /// <summary>是否已关闭。</summary>
    public bool Closed { get; private set; }

    /// <inheritdoc />
    public void Submit(JsonObject record, int step, int? actionObservationIndex)
    {
        lock (Records)
        {
            Records.Add((record, step, actionObservationIndex));
        }
    }

    /// <inheritdoc />
    public void Check()
    {
    }

    /// <summary>运行事件。</summary>
    public List<JsonObject> Events { get; } = [];

    /// <inheritdoc />
    public void WriteServerConfig(JsonObject record) => ServerConfigs.Add(record);

    /// <inheritdoc />
    public void WriteEvent(JsonObject record)
    {
        lock (Events)
        {
            Events.Add(record);
        }
    }

    /// <inheritdoc />
    public void Close() => Closed = true;
}

/// <summary>记录全部通知的监视器。</summary>
public sealed class RecordingMonitor : IAgentMonitor
{
    /// <summary>状态变化。</summary>
    public ConcurrentQueue<AgentStatus> Statuses { get; } = new();

    /// <summary>开始执行的动作。</summary>
    public ConcurrentQueue<(int Index, IReadOnlyList<ActionSlice> Action)> Actions { get; } = new();

    /// <summary>完成的记录。</summary>
    public ConcurrentQueue<JsonObject> Records { get; } = new();

    /// <inheritdoc />
    public void OnStatus(AgentStatus status) => Statuses.Enqueue(status);

    /// <inheritdoc />
    public void OnActionStarted(int observationIndex, IReadOnlyList<ActionSlice> action) =>
        Actions.Enqueue((observationIndex, action));

    /// <summary>执行完的切片：实际时长与目标时长（秒）。</summary>
    public ConcurrentQueue<(double Actual, double Target)> Slices { get; } = new();

    /// <inheritdoc />
    public void OnRecord(JsonObject record) => Records.Enqueue(record);

    /// <inheritdoc />
    public void OnSliceExecuted(double actualSeconds, double targetSeconds) => Slices.Enqueue((actualSeconds, targetSeconds));
}

/// <summary>
/// 可编程的模型服务：按顺序返回预设的回复或异常；用完后重复最后一项。
/// </summary>
public sealed class FakeModelServer : IModelServerConnection
{
    /// <summary>预设的回复：字符串为回复文本，异常则抛出。</summary>
    private readonly List<object> _script = [];

    /// <summary>下一个回复的位置。</summary>
    private int _position;

    /// <summary>收到的请求。</summary>
    public ConcurrentQueue<ModelRequest> Requests { get; } = new();

    /// <summary>reset 调用次数。</summary>
    public int ResetCount;

    /// <summary>每次回复前的延迟。</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(5);

    /// <summary>reset 时抛出的异常。</summary>
    public Exception? ResetError { get; set; }

    /// <summary>reasoning 模式下返回的上下文。</summary>
    public Func<JsonObject>? ReasoningContext { get; set; }

    /// <inheritdoc />
    public ModelMode? Mode { get; set; } = ModelMode.Instant;

    /// <inheritdoc />
    public string ApiUrl => "http://localhost:8000/v1/chat/completions";

    /// <inheritdoc />
    public JsonObject? LastRequestTiming { get; private set; }

    /// <summary>追加回复。</summary>
    public FakeModelServer Reply(params object[] items)
    {
        _script.AddRange(items);
        return this;
    }

    /// <inheritdoc />
    public Task<ServerConfig> CheckServerConfigAsync(CancellationToken cancellationToken)
    {
        var values = new JsonObject
        {
            ["reasoning"] = Mode == ModelMode.Reasoning,
            ["force_thinking_steps"] = 120,
            ["action_window_frames"] = 120,
            ["max_len"] = 131072,
        };
        int? rounds = Mode == ModelMode.Reasoning ? 15 : null;
        if (rounds is not null)
        {
            values["reasoning_history_rounds"] = rounds;
        }

        return Task.FromResult(new ServerConfig(Mode!.Value, 120, 120, 131072, rounds, values));
    }

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref ResetCount);
        return ResetError is null ? Task.CompletedTask : Task.FromException(ResetError);
    }

    /// <inheritdoc />
    public async Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        var timing = new JsonObject
        {
            ["request_id"] = Guid.NewGuid().ToString("N"),
            ["request_started_at_unix"] = (DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds,
        };
        LastRequestTiming = timing;
        await Task.Delay(Delay, cancellationToken);
        var item = _script.Count == 0 ? DefaultReply : _script[Math.Min(_position++, _script.Count - 1)];
        if (item is Exception exception)
        {
            throw exception;
        }

        var context = Mode == ModelMode.Reasoning ? ReasoningContext?.Invoke() ?? new JsonObject { ["history"] = new JsonArray() } : null;
        return new ModelReply((string)item, (JsonObject)timing.DeepClone(), context, new JsonObject { ["_latency_ms"] = 5 });
    }

    /// <summary>默认回复：按住 W。</summary>
    public const string DefaultReply =
        "<|action_start|>0 0 0<|action_sep|> W<|action_sep|> W<|action_sep|> W<|action_sep|> W<|action_sep|> W<|action_sep|> W<|action_end|>";

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
