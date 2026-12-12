namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 一次状态变化。
/// </summary>
/// <param name="State">新状态。</param>
/// <param name="Message">说明文字，可为空。</param>
/// <param name="Deadline">状态的截止时刻（单调时间，秒），如失焦等待和退避的结束时刻；没有时为 null。</param>
public sealed record AgentStatus(AgentState State, string? Message = null, double? Deadline = null);
