using System.Text.Json.Serialization;

namespace LumineDesk.Infrastructure.Logging;

/// <summary>
/// 执行日志序列化所需的类型元数据（源生成）。记录中的 <c>processed_frame</c> 以 <c>JsonValue.Create(byte[])</c> 保存，
/// 写出时要由选项中的 TypeInfoResolver 提供 byte[] 的转换器（输出 base64，与原版相同）；
/// 选项不指定 TypeInfoResolver 时 <c>JsonNode.WriteTo</c> 会直接抛出异常。
/// </summary>
[JsonSerializable(typeof(byte[]))]
internal sealed partial class RunLogJsonContext : JsonSerializerContext;
