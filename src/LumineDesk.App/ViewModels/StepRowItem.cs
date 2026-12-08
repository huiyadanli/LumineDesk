using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>详情表中的一行（预先格式化好的文本）。</summary>
/// <param name="Row">步骤摘要。</param>
public sealed record StepRowItem(StepRow Row)
{
    /// <summary>观察序号。</summary>
    public int Index => Row.ObservationIndex;

    /// <summary>收到回复的本地时间。</summary>
    public string Time => Row.ReceivedAtUnix is { } unix
        ? DateTimeOffset.FromUnixTimeMilliseconds((long)(unix * 1000)).LocalDateTime.ToString("HH:mm:ss.fff")
        : "—";

    /// <summary>状态（原始值，与 JSONL 的 action_status 相同）。</summary>
    public string Status => Row.Status;

    /// <summary>状态的中文显示名，未知的状态原样显示。</summary>
    public string StatusText => Row.Status switch
    {
        "executed" => "已执行",
        "discarded" => "已丢弃",
        "cancelled" => "已中断",
        "interrupted" => "已中断",
        "inference_error" => "推理出错",
        "empty_action" => "无效动作",
        "failed" => "失败",
        _ => Row.Status,
    };

    /// <summary>推理往返。</summary>
    public string Inference => SnapshotText.Ms(Row.InferenceMs);

    /// <summary>端到端。</summary>
    public string EndToEnd => SnapshotText.Ms(Row.EndToEndMs);

    /// <summary>服务端总计。</summary>
    public string Server => SnapshotText.Ms(Row.ServerMs);

    /// <summary>截图帧龄。</summary>
    public string Age => SnapshotText.Ms(Row.ObservationAgeMs);

    /// <summary>输入 token 数。</summary>
    public string Tokens => Row.PromptTokens?.ToString("N0") ?? "—";

    /// <summary>是否思考。</summary>
    public string Reasoning => Row.Reasoning ? "✓" : string.Empty;

    /// <summary>思考内容（单行）。</summary>
    public string ThoughtLine => Row.Thought.ReplaceLineEndings(" ");

    /// <summary>是否出错（含无效动作）。</summary>
    public bool IsError => Row.Error is not null || Row.Status is "inference_error" or "empty_action";

    /// <summary>选中行的完整内容。</summary>
    public string Detail =>
        $"#{Row.ObservationIndex} · {Time} · {StatusText}（{Row.Status}）\n" +
        $"动作：{Row.Action}\n" +
        (Row.ContinuityReason is { } reason ? $"交接：{reason}\n" : string.Empty) +
        (Row.Error is { } error ? $"错误：{error}\n" : string.Empty) +
        (Row.Thought.Length > 0 ? $"思考：{Row.Thought}" : string.Empty);
}
