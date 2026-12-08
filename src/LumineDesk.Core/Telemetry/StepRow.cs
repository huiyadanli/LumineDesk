namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 运行详情中的一行：从一条步骤记录中取出的摘要。
/// </summary>
/// <param name="Sequence">本会话内的序号，从 1 开始。</param>
/// <param name="ObservationIndex">观察序号。</param>
/// <param name="ReceivedAtUnix">收到回复的时刻，没有时为 null。</param>
/// <param name="Status">动作状态（executed、discarded、inference_error 等）。</param>
/// <param name="InferenceMs">推理往返。</param>
/// <param name="EndToEndMs">截图到动作开始。</param>
/// <param name="ServerMs">服务端总计。</param>
/// <param name="ObservationAgeMs">截图帧龄。</param>
/// <param name="PromptTokens">输入 token 数。</param>
/// <param name="Reasoning">是否输出了思考。</param>
/// <param name="Thought">思考内容。</param>
/// <param name="Action">动作文本。</param>
/// <param name="ContinuityReason">动作交接的结果。</param>
/// <param name="Error">错误。</param>
public sealed record StepRow(
    long Sequence,
    int ObservationIndex,
    double? ReceivedAtUnix,
    string Status,
    double? InferenceMs,
    double? EndToEndMs,
    double? ServerMs,
    double? ObservationAgeMs,
    int? PromptTokens,
    bool Reasoning,
    string Thought,
    string Action,
    string? ContinuityReason,
    string? Error);
