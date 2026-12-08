namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 会话内的步数统计。
/// </summary>
/// <param name="Steps">已记录的步数（请求数）。</param>
/// <param name="Executed">执行了动作的步数。</param>
/// <param name="ReasoningRounds">输出了思考的步数。</param>
/// <param name="InferenceErrors">推理出错（含无效动作）的步数。</param>
/// <param name="Discarded">回复被丢弃（人手接管、停止）的步数。</param>
/// <param name="Cancelled">请求被中断的步数。</param>
/// <param name="ContextResets">重置服务端上下文的次数。</param>
public sealed record StepCounters(
    int Steps,
    int Executed,
    int ReasoningRounds,
    int InferenceErrors,
    int Discarded,
    int Cancelled,
    int ContextResets);
