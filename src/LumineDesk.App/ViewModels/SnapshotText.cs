using LumineDesk.App.Localization;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// “开始”页、遮罩和统计页共用的快照文本格式。
/// </summary>
public static class SnapshotText
{
    /// <summary>上下文占用，没有数据时为 “—”。</summary>
    public static string Context(Translator translator, ContextUsage context)
    {
        var parts = new List<string>();
        if (context.PromptTokens is { } prompt)
        {
            parts.Add(context.MaxLen is { } maxLen
                ? translator.Format("snapshot.promptTokensOf", prompt, maxLen)
                : translator.Format("snapshot.promptTokens", prompt));
        }

        if (context.CompletionTokens is { } completion)
        {
            parts.Add(translator.Format("snapshot.completionTokens", completion));
        }

        if (context.HistoryRounds is { } rounds)
        {
            parts.Add(translator.Format("snapshot.historyRounds", rounds, context.HistoryRoundLimit?.ToString() ?? "?"));
        }

        if (context.ActionFrames is { } frames)
        {
            parts.Add(translator.Format("snapshot.actionFrames", frames, context.ActionWindowFrames?.ToString() ?? "?"));
        }

        return parts.Count == 0 ? "—" : string.Join(" · ", parts);
    }

    /// <summary>状态的持续时长、倒计时和说明；已停止时只有说明。</summary>
    /// <param name="translator">翻译。</param>
    /// <param name="snapshot">快照。</param>
    /// <param name="unixNow">当前 Unix 时间。</param>
    /// <param name="monotonicNow">当前单调时间（与 <see cref="AgentStatus.Deadline"/> 同一时钟）。</param>
    public static string? StateDetail(Translator translator, TelemetrySnapshot snapshot, double unixNow, double monotonicNow)
    {
        var status = snapshot.Status;
        var parts = new List<string>();
        if (status.State is not (AgentState.Stopped or AgentState.Failed))
        {
            parts.Add(translator.Format("snapshot.seconds", unixNow - snapshot.StatusSinceUnix));
        }

        if (status.Deadline is { } deadline)
        {
            parts.Add(translator.Format("snapshot.remaining", Math.Max(0, deadline - monotonicNow)));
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
