using System.IO;
using System.Text.Json;

namespace LumineDesk.App.Localization;

/// <summary>
/// 一种语言的全部译文，从 JSON 读取。文件格式：
/// <code>
/// {
///   "code": "en-US",
///   "name": "English",
///   "strings": { "nav": { "home": "Start" } }
/// }
/// </code>
/// <c>strings</c> 中的嵌套对象按 “父键.子键” 展平，例如 <c>nav.home</c>。译文中的 <c>{0}</c>、<c>{1}</c> 是格式化参数。
/// </summary>
public sealed class LanguagePack
{
    /// <summary>创建语言包。</summary>
    /// <param name="code">语言代码（如 zh-CN、en-US）。</param>
    /// <param name="name">语言自身的名称（如 “简体中文”、“English”），显示在语言选择中。</param>
    /// <param name="strings">展平后的译文。</param>
    public LanguagePack(string code, string name, IReadOnlyDictionary<string, string> strings)
    {
        Code = code;
        Name = name;
        Strings = strings;
    }

    /// <summary>语言代码。</summary>
    public string Code { get; }

    /// <summary>语言自身的名称。</summary>
    public string Name { get; }

    /// <summary>展平后的译文，键区分大小写。</summary>
    public IReadOnlyDictionary<string, string> Strings { get; }

    /// <summary>从 JSON 流读取语言包。</summary>
    /// <param name="stream">UTF-8 JSON。</param>
    /// <exception cref="InvalidDataException">缺少 code、name 或 strings，或译文不是字符串。</exception>
    public static LanguagePack Load(Stream stream)
    {
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        var root = document.RootElement;
        var code = ReadString(root, "code");
        var name = ReadString(root, "name");
        if (!root.TryGetProperty("strings", out var strings) || strings.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"Language pack {code} has no \"strings\" object");
        }

        var flat = new Dictionary<string, string>(StringComparer.Ordinal);
        Flatten(strings, prefix: null, flat, code);
        return new LanguagePack(code, name, flat);
    }

    /// <summary>读取必填的字符串字段。</summary>
    private static string ReadString(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : throw new InvalidDataException($"Language pack has no \"{property}\"");

    /// <summary>把嵌套对象展平为 “a.b.c” 形式的键。</summary>
    private static void Flatten(JsonElement element, string? prefix, Dictionary<string, string> result, string code)
    {
        foreach (var property in element.EnumerateObject())
        {
            var key = prefix is null ? property.Name : $"{prefix}.{property.Name}";
            switch (property.Value.ValueKind)
            {
                case JsonValueKind.Object:
                    Flatten(property.Value, key, result, code);
                    break;
                case JsonValueKind.String:
                    result[key] = property.Value.GetString()!;
                    break;
                default:
                    throw new InvalidDataException($"Language pack {code}: \"{key}\" must be a string or an object");
            }
        }
    }
}
