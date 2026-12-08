using System.Text.Json.Nodes;

namespace LumineDesk.Core.Protocol;

/// <summary>
/// 一个 33 ms 动作切片：本切片的鼠标相对位移、滚轮量，以及按住的按键（原版的 <c>((dx, dy, wheel), [keys])</c>）。
/// </summary>
/// <param name="Dx">水平相对位移，正数向右。</param>
/// <param name="Dy">垂直相对位移，正数向下。</param>
/// <param name="Wheel">滚轮格数，正数向上。</param>
/// <param name="Keys">本切片按住的按键，使用规范按键名（见 <see cref="KeyNames"/>）。</param>
public sealed record ActionSlice(int Dx, int Dy, int Wheel, IReadOnlyList<string> Keys)
{
    /// <summary>空切片：不移动鼠标，不按任何键。</summary>
    public static ActionSlice Empty { get; } = new(0, 0, 0, []);

    /// <summary>是否有任何鼠标位移或滚轮（原版的 <c>any(mouse)</c>）。</summary>
    public bool HasMouse => Dx != 0 || Dy != 0 || Wheel != 0;

    /// <summary>
    /// 转为与原版 JSONL 相同的形状：<c>[[dx, dy, wheel], ["w", "a"]]</c>。
    /// </summary>
    public JsonArray ToJson()
    {
        var keys = new JsonArray();
        foreach (var key in Keys)
        {
            keys.Add(key);
        }

        return new JsonArray(new JsonArray(Dx, Dy, Wheel), keys);
    }

    /// <summary>把一批切片转为 JSON 数组。</summary>
    public static JsonArray ToJson(IReadOnlyList<ActionSlice> batch)
    {
        var array = new JsonArray();
        foreach (var slice in batch)
        {
            array.Add(slice.ToJson());
        }

        return array;
    }
}
