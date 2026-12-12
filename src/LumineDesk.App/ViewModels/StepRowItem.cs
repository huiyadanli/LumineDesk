using LumineDesk.App.Localization;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>详情表中的一行（文字在创建时按当前语言生成，切换语言后整表重建）。</summary>
/// <param name="Row">步骤摘要。</param>
/// <param name="Translator">翻译。</param>
public sealed record StepRowItem(StepRow Row, Translator Translator)
{
    /// <summary>观察序号。</summary>
    public int Index => Row.ObservationIndex;

    /// <summary>收到回复的本地时间。</summary>
    public string Time => Row.ReceivedAtUnix is { } unix
        ? DateTimeOffset.FromUnixTimeMilliseconds((long)(unix * 1000)).LocalDateTime.ToString("HH:mm:ss.fff")
        : "—";

    /// <summary>状态（原始值，与 JSONL 的 action_status 相同）。</summary>
    public string Status => Row.Status;

    /// <summary>状态的显示名，未知的状态原样显示。</summary>
    public string StatusText => Row.Status switch
    {
        "executed" or "discarded" or "cancelled" or "interrupted" or "inference_error" or "empty_action" or "failed" =>
            Translator.Get($"records.status.{Row.Status}"),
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
        $"#{Row.ObservationIndex} · {Time} · {StatusText} ({Row.Status})\n" +
        Translator.Format("records.detail.action", Row.Action) + "\n" +
        (Row.ContinuityReason is { } reason ? Translator.Format("records.detail.continuity", reason) + "\n" : string.Empty) +
        (Row.Error is { } error ? Translator.Format("records.detail.error", error) + "\n" : string.Empty) +
        (Row.Thought.Length > 0 ? Translator.Format("records.detail.thought", Row.Thought) : string.Empty);
}
