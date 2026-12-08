using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 会话开始时确定的信息（服务端配置已读取、system prompt 已拼好）。
/// </summary>
/// <param name="Game">游戏配置名。</param>
/// <param name="Instruction">任务指令。</param>
/// <param name="Mode">服务端模式。</param>
/// <param name="ApiUrl">模型服务地址。</param>
/// <param name="MaxLen">服务端上下文长度（token），未知时为 null。</param>
/// <param name="ActionWindowFrames">服务端动作历史窗口（帧），未知时为 null。</param>
/// <param name="ReasoningHistoryRounds">思考历史保留轮数（reasoning 模式）。</param>
/// <param name="ForceThinkingSteps">服务端强制思考的步数间隔，0 表示不强制。</param>
/// <param name="LogPath">JSONL 日志路径。</param>
public sealed record SessionInfo(
    string Game,
    string Instruction,
    ModelMode Mode,
    string ApiUrl,
    int? MaxLen,
    int? ActionWindowFrames,
    int? ReasoningHistoryRounds,
    int ForceThinkingSteps,
    string? LogPath);
