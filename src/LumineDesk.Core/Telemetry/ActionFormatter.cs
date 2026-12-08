using System.Text;
using System.Text.Json.Nodes;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 把一批动作切片转为简短的可读文本，如 “W Shift ×6 · 鼠标 (120, -30)”。
/// </summary>
public static class ActionFormatter
{
    /// <summary>格式化一批切片：合并相邻相同的按键组合，汇总鼠标移动和滚轮。</summary>
    public static string Format(IReadOnlyList<ActionSlice> action)
    {
        if (action.Count == 0)
        {
            return "(none)";
        }

        var builder = new StringBuilder();
        var index = 0;
        while (index < action.Count)
        {
            var keys = action[index].Keys;
            var run = 1;
            while (index + run < action.Count && action[index + run].Keys.SequenceEqual(keys))
            {
                run++;
            }

            if (builder.Length > 0)
            {
                builder.Append(" → ");
            }

            builder.Append(keys.Count == 0 ? "—" : string.Join(' ', keys.Select(Display)));
            if (run > 1)
            {
                builder.Append(" ×").Append(run);
            }

            index += run;
        }

        var dx = action.Sum(slice => slice.Dx);
        var dy = action.Sum(slice => slice.Dy);
        var wheel = action.Sum(slice => slice.Wheel);
        if (dx != 0 || dy != 0)
        {
            builder.Append(" · mouse (").Append(dx).Append(", ").Append(dy).Append(')');
        }

        if (wheel != 0)
        {
            builder.Append(" · wheel ").Append(wheel);
        }

        return builder.ToString();
    }

    /// <summary>
    /// 从记录中的 <c>action_string</c>（<c>[[[dx, dy, wheel], [keys]], ...]</c>）还原切片，格式不对时返回 null。
    /// </summary>
    public static IReadOnlyList<ActionSlice>? FromJson(JsonNode? node)
    {
        if (node is not JsonArray batch)
        {
            return null;
        }

        var slices = new List<ActionSlice>(batch.Count);
        foreach (var item in batch)
        {
            if (item is not JsonArray { Count: 2 } pair || pair[0] is not JsonArray { Count: 3 } mouse
                                                       || pair[1] is not JsonArray keys)
            {
                return null;
            }

            try
            {
                slices.Add(new ActionSlice(mouse[0]!.GetValue<int>(), mouse[1]!.GetValue<int>(), mouse[2]!.GetValue<int>(),
                    keys.Select(key => key!.GetValue<string>()).ToArray()));
            }
            catch (Exception exception) when (exception is InvalidOperationException or FormatException or NullReferenceException)
            {
                return null;
            }
        }

        return slices;
    }

    /// <summary>按键的显示名：字母大写，其余首字母大写。</summary>
    private static string Display(string key) =>
        key.Length == 1 ? key.ToUpperInvariant() : KeyNames.MouseButtons.Contains(key) ? key : char.ToUpperInvariant(key[0]) + key[1..];
}
