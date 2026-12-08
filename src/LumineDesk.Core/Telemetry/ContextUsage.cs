namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 最近一次请求的上下文占用。
/// </summary>
/// <param name="PromptTokens">输入 token 数。</param>
/// <param name="CompletionTokens">生成 token 数。</param>
/// <param name="MaxLen">服务端上下文长度。</param>
/// <param name="HistoryRounds">本次实际带上的思考历史轮数（reasoning 模式）。</param>
/// <param name="HistoryRoundLimit">思考历史保留轮数上限。</param>
/// <param name="ActionFrames">本次之前的动作历史帧数。</param>
/// <param name="ActionWindowFrames">动作历史窗口。</param>
/// <param name="FinishReason">结束原因（stop、length 等）。</param>
public sealed record ContextUsage(
    int? PromptTokens,
    int? CompletionTokens,
    int? MaxLen,
    int? HistoryRounds,
    int? HistoryRoundLimit,
    int? ActionFrames,
    int? ActionWindowFrames,
    string? FinishReason)
{
    /// <summary>输入 token 占上下文长度的比例，未知时为 null。</summary>
    public double? Fill => PromptTokens is { } tokens && MaxLen is > 0 ? (double)tokens / MaxLen.Value : null;
}
