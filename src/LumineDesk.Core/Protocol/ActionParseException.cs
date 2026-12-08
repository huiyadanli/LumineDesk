namespace LumineDesk.Core.Protocol;

/// <summary>
/// 模型输出不符合动作协议（对应原版在 parse 阶段抛出的 <c>ValueError</c>）。
/// 解析阶段的此类错误按原版规则视为可重试。
/// </summary>
public sealed class ActionParseException(string message) : FormatException(message);
