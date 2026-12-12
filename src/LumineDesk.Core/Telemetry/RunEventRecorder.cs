using System.Text;
using System.Text.Json.Nodes;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 根据状态变化生成运行事件：进入用户接管、切回游戏、游戏失焦、重试退避、上下文重置时开始一个事件，
/// 离开该状态时写入开始与结束时刻、时长和结束原因。原版只累计失焦时长，这里补上每一次的明细。
/// </summary>
public sealed class RunEventRecorder : IAgentMonitor
{
    /// <summary>需要记录的状态及其事件名。</summary>
    private static readonly IReadOnlyDictionary<AgentState, string> EventNames = new Dictionary<AgentState, string>
    {
        [AgentState.UserTakeover] = "user_takeover",
        [AgentState.Refocusing] = "refocus",
        [AgentState.FocusLost] = "focus_lost",
        [AgentState.RetryBackoff] = "retry_backoff",
        [AgentState.ContextReset] = "context_reset",
    };

    /// <summary>执行日志。</summary>
    private readonly IRunLog _log;

    /// <summary>时钟。</summary>
    private readonly IClock _clock;

    /// <summary>保护 <see cref="_open"/>（通知来自协调线程和动作线程）。</summary>
    private readonly object _lock = new();

    /// <summary>尚未结束的事件。</summary>
    private OpenEvent? _open;

    /// <summary>创建记录器。</summary>
    public RunEventRecorder(IRunLog log, IClock clock)
    {
        _log = log;
        _clock = clock;
    }

    /// <inheritdoc />
    public void OnStatus(AgentStatus status)
    {
        lock (_lock)
        {
            // 同一状态的重复通知（如退避中更新原因）不拆分事件。
            if (_open is { } open)
            {
                if (open.State == status.State)
                {
                    return;
                }

                Write(open, SnakeCase(status.State), null);
                _open = null;
            }

            if (EventNames.ContainsKey(status.State))
            {
                _open = new OpenEvent(status.State, _clock.Now, _clock.UnixNow, status.Message);
            }
        }
    }

    /// <inheritdoc />
    public void OnActionStarted(int observationIndex, IReadOnlyList<ActionSlice> action)
    {
    }

    /// <inheritdoc />
    public void OnRecord(JsonObject record)
    {
    }

    /// <summary>会话结束：写出尚未结束的事件。必须在关闭日志之前调用。</summary>
    /// <param name="outcome">结束方式（completed、stopped、failed）。</param>
    /// <param name="error">失败原因。</param>
    public void Complete(string outcome, string? error)
    {
        lock (_lock)
        {
            if (_open is { } open)
            {
                Write(open, outcome, error);
                _open = null;
            }
        }
    }

    /// <summary>写出一个事件。</summary>
    private void Write(OpenEvent open, string endedBy, string? error)
    {
        var record = new JsonObject
        {
            ["event"] = EventNames[open.State],
            ["started_at_unix"] = open.StartedUnix,
            ["ended_at_unix"] = _clock.UnixNow,
            ["duration_ms"] = (_clock.Now - open.StartedMonotonic) * 1000,
            ["message"] = open.Message,
            ["ended_by"] = endedBy,
        };
        if (error is not null)
        {
            record["error"] = error;
        }

        _log.WriteEvent(record);
    }

    /// <summary>状态名转为 snake_case（FocusLost → focus_lost）。</summary>
    private static string SnakeCase(AgentState state)
    {
        var name = state.ToString();
        var builder = new StringBuilder(name.Length + 4);
        for (var index = 0; index < name.Length; index++)
        {
            if (char.IsUpper(name[index]) && index > 0)
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(name[index]));
        }

        return builder.ToString();
    }

    /// <summary>进行中的事件。</summary>
    /// <param name="State">状态。</param>
    /// <param name="StartedMonotonic">开始时刻（单调时钟）。</param>
    /// <param name="StartedUnix">开始时刻（Unix 秒）。</param>
    /// <param name="Message">开始时的说明。</param>
    private sealed record OpenEvent(AgentState State, double StartedMonotonic, double StartedUnix, string? Message);
}
