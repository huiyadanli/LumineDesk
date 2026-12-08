using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 运行页、遮罩和详情页共用的快照文本格式。
/// </summary>
public static class SnapshotText
{
    /// <summary>步数统计。</summary>
    public static string Counters(StepCounters counters) =>
        $"步数 {counters.Steps} · 执行 {counters.Executed} · 思考 {counters.ReasoningRounds} · " +
        $"错误 {counters.InferenceErrors} · 丢弃 {counters.Discarded} · 上下文重置 {counters.ContextResets}";

    /// <summary>上下文占用，没有数据时为 “—”。</summary>
    public static string Context(ContextUsage context)
    {
        var parts = new List<string>();
        if (context.PromptTokens is { } prompt)
        {
            parts.Add(context.MaxLen is { } maxLen ? $"输入 {prompt:N0} / {maxLen:N0} token" : $"输入 {prompt:N0} token");
        }

        if (context.CompletionTokens is { } completion)
        {
            parts.Add($"生成 {completion}");
        }

        if (context.HistoryRounds is { } rounds)
        {
            parts.Add($"思考历史 {rounds}/{context.HistoryRoundLimit?.ToString() ?? "?"} 轮");
        }

        if (context.ActionFrames is { } frames)
        {
            parts.Add($"动作历史 {frames}/{context.ActionWindowFrames?.ToString() ?? "?"} 帧");
        }

        return parts.Count == 0 ? "—" : string.Join(" · ", parts);
    }

    /// <summary>状态的持续时长、倒计时和说明；已停止时只有说明。</summary>
    /// <param name="snapshot">快照。</param>
    /// <param name="unixNow">当前 Unix 时间。</param>
    /// <param name="monotonicNow">当前单调时间（与 <see cref="AgentStatus.Deadline"/> 同一时钟）。</param>
    public static string? StateDetail(TelemetrySnapshot snapshot, double unixNow, double monotonicNow)
    {
        var status = snapshot.Status;
        var parts = new List<string>();
        if (status.State is not (AgentState.Stopped or AgentState.Failed))
        {
            parts.Add($"{unixNow - snapshot.StatusSinceUnix:F1} 秒");
        }

        if (status.Deadline is { } deadline)
        {
            parts.Add($"剩余 {Math.Max(0, deadline - monotonicNow):F1} 秒");
        }

        if (!string.IsNullOrEmpty(status.Message))
        {
            parts.Add(status.Message);
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>毫秒值，没有值时为 “—”。</summary>
    public static string Ms(double? value) => value switch
    {
        null => "—",
        < 10 and > -10 => value.Value.ToString("F2"),
        < 100 and > -100 => value.Value.ToString("F1"),
        _ => value.Value.ToString("F0"),
    };

    /// <summary>时长 m:ss 或 h:mm:ss。</summary>
    public static string Duration(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return span.TotalHours >= 1 ? span.ToString(@"h\:mm\:ss") : span.ToString(@"m\:ss");
    }

    /// <summary>状态的颜色（运行绿色、暂停琥珀色、出错红色、其他灰色）。</summary>
    public static string StateColor(AgentState state) => state switch
    {
        AgentState.Running => "#FF81C784",
        AgentState.UserTakeover or AgentState.FocusLost or AgentState.Refocusing or AgentState.RetryBackoff
            or AgentState.ContextReset => "#FFFFB74D",
        AgentState.Failed => "#FFE57373",
        _ => "#FFB0BEC5",
    };
}
