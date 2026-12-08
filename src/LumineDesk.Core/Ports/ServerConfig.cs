using System.Text.Json.Nodes;

namespace LumineDesk.Core.Ports;

/// <summary>
/// 服务端 /health 报告的上下文策略（原版 <c>check_server_config</c> 的返回值）。
/// </summary>
/// <param name="Mode">评测模式。</param>
/// <param name="ForceThinkingSteps">强制思考的步数间隔。</param>
/// <param name="ActionWindowFrames">动作帧窗口大小。</param>
/// <param name="MaxLen">上下文最大长度（token）。</param>
/// <param name="ReasoningHistoryRounds">保留的思考轮数，只在 reasoning 模式下有值。</param>
/// <param name="Values">原版记录到日志中的全部字段（含采样参数）。</param>
public sealed record ServerConfig(
    ModelMode Mode,
    int ForceThinkingSteps,
    JsonNode? ActionWindowFrames,
    JsonNode? MaxLen,
    int? ReasoningHistoryRounds,
    JsonObject Values);
