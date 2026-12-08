namespace LumineDesk.Core.Protocol;

/// <summary>
/// 一次模型回复的解析结果：思考内容与一批动作切片。
/// </summary>
/// <param name="Thought">清理后的思考文本，没有思考时为空字符串。</param>
/// <param name="Actions">固定 <see cref="ActionTiming.NumChunk"/> 个切片。</param>
public sealed record ParsedOutput(string Thought, IReadOnlyList<ActionSlice> Actions);
