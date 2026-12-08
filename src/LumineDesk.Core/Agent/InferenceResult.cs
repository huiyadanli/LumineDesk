using System.Text.Json.Nodes;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 一次推理的结果：思考、动作和日志记录（原版 <c>infer_action</c> 的返回值）。
/// 失败时 <see cref="Action"/> 为空动作批次，<see cref="Record"/> 带有 error 字段。
/// </summary>
/// <param name="Thought">思考文本。</param>
/// <param name="Action">动作批次。</param>
/// <param name="Record">日志记录。</param>
public sealed record InferenceResult(string Thought, IReadOnlyList<ActionSlice> Action, JsonObject Record)
{
    /// <summary>记录中是否有错误。</summary>
    public bool HasError => Record.ContainsKey("error");
}
