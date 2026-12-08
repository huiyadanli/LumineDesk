using System.Text.Json;
using System.Text.Json.Nodes;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 读取和合并日志记录字段的辅助方法。记录与原版一样是有序的键值对象，字段名保持原版写法。
/// </summary>
public static class RecordFields
{
    /// <summary>读取数值字段，不存在或不是数值时返回 null。</summary>
    public static double? GetDouble(this JsonObject record, string key)
    {
        return record[key] is JsonValue value ? AsDouble(value) : null;
    }

    /// <summary>读取整数字段，不存在或不是整数时返回 null。</summary>
    public static int? GetInt(this JsonObject record, string key)
    {
        if (record[key] is not JsonValue value)
        {
            return null;
        }

        if (value.TryGetValue<int>(out var number))
        {
            return number;
        }

        if (value.TryGetValue<long>(out var wide) && wide is >= int.MinValue and <= int.MaxValue)
        {
            return (int)wide;
        }

        return value.TryGetValue<JsonElement>(out var element) && element.ValueKind == JsonValueKind.Number
               && element.TryGetInt32(out var parsed)
            ? parsed
            : null;
    }

    /// <summary>读取字符串字段。</summary>
    public static string? GetString(this JsonObject record, string key)
    {
        return record[key] is JsonValue value && value.GetValueKind() == JsonValueKind.String
            ? value.GetValue<string>()
            : null;
    }

    /// <summary>读取布尔字段，不存在或不是布尔值时返回 <paramref name="defaultValue"/>。</summary>
    public static bool GetBool(this JsonObject record, string key, bool defaultValue = false)
    {
        return record[key] is JsonValue value && value.GetValueKind() is JsonValueKind.True or JsonValueKind.False
            ? value.GetValueKind() == JsonValueKind.True
            : defaultValue;
    }

    /// <summary>把任意数值节点转为 double，不是数值时返回 null。</summary>
    public static double? AsDouble(JsonValue value)
    {
        if (value.GetValueKind() != JsonValueKind.Number)
        {
            return null;
        }

        if (value.TryGetValue<double>(out var number))
        {
            return number;
        }

        if (value.TryGetValue<long>(out var wide))
        {
            return wide;
        }

        if (value.TryGetValue<int>(out var integer))
        {
            return integer;
        }

        if (value.TryGetValue<float>(out var single))
        {
            return single;
        }

        if (value.TryGetValue<decimal>(out var exact))
        {
            return (double)exact;
        }

        return value.TryGetValue<JsonElement>(out var element) ? element.GetDouble() : null;
    }

    /// <summary>
    /// 把 source 的字段复制进 target，同名字段被覆盖（原版 <c>dict.update</c>）。
    /// </summary>
    public static void Merge(this JsonObject target, JsonObject source)
    {
        foreach (var (key, value) in source)
        {
            target[key] = value?.DeepClone();
        }
    }
}
