using System.Text.Json.Nodes;

namespace LumineDesk.Core.Ports;

/// <summary>
/// 一次推理的回复。
/// </summary>
/// <param name="Content">模型回复文本。</param>
/// <param name="Timing">传输耗时记录，字段与原版 <c>last_request_timing</c> 相同。</param>
/// <param name="ReasoningContext">reasoning 模式下服务端实际使用的思考历史（图片已替换为占位）。</param>
/// <param name="Usage">服务端返回的 usage、_latency_ms、_gpu_wall_ms 等统计，用于展示。</param>
public sealed record ModelReply(string Content, JsonObject Timing, JsonObject? ReasoningContext, JsonObject? Usage);
