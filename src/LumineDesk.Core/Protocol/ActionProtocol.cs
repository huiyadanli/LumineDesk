using System.Globalization;
using System.Text.RegularExpressions;

namespace LumineDesk.Core.Protocol;

/// <summary>
/// 模型动作协议（原版 <c>model/action_protocol.py</c> 的逐段移植）。
/// 回复格式：<c>[&lt;|thought_start|&gt;…&lt;|thought_end|&gt;]&lt;|action_start|&gt;dx dy wheel&lt;|action_sep|&gt;keys…&lt;|action_end|&gt;</c>。
/// </summary>
public static partial class ActionProtocol
{
    /// <summary>一批动作中 dx / dy 的上限（绝对值）。</summary>
    public const int MaxMouseDelta = 10_000;

    /// <summary>一批动作中滚轮的上限（绝对值）。</summary>
    public const int MaxWheelDelta = 120;

    /// <summary>动作块开始标记。</summary>
    public const string ActionStart = "<|action_start|>";

    /// <summary>切片分隔标记。</summary>
    public const string ActionSeparator = "<|action_sep|>";

    /// <summary>动作块结束标记。</summary>
    public const string ActionEnd = "<|action_end|>";

    /// <summary>思考开始标记。</summary>
    public const string ThoughtStart = "<|thought_start|>";

    /// <summary>思考结束标记。</summary>
    public const string ThoughtEnd = "<|thought_end|>";

    /// <summary>
    /// 返回一批全新的空动作（原版 <c>empty_action_batch</c>），推理失败时作为占位。
    /// </summary>
    public static IReadOnlyList<ActionSlice> EmptyBatch()
    {
        var batch = new ActionSlice[ActionTiming.NumChunk];
        Array.Fill(batch, ActionSlice.Empty);
        return batch;
    }

    /// <summary>
    /// 把有符号整数 total 拆成 chunkCount 份，总和保持不变（原版 <c>split_evenly</c>）。
    /// 余数逐个分给前面的切片，例如 100 拆成 6 份为 [17, 17, 17, 17, 16, 16]，-5 为 [-1, -1, -1, -1, -1, 0]。
    /// </summary>
    public static int[] SplitEvenly(int total, int chunkCount)
    {
        var magnitude = Math.Abs((long)total);
        var baseValue = magnitude / chunkCount;
        var remainder = magnitude % chunkCount;
        var direction = total >= 0 ? 1 : -1;
        var result = new int[chunkCount];
        for (var index = 0; index < chunkCount; index++)
        {
            result[index] = (int)(direction * (baseValue + (index < remainder ? 1 : 0)));
        }

        return result;
    }

    /// <summary>
    /// 解析模型输出，返回思考内容和 6 个安全的动作切片（原版 <c>parse_output</c>）。
    /// 只有 &lt;|action_sep|&gt; 能分隔切片；接受 1~6 个键盘切片，缺少的切片不按键但仍分担 dx/dy，
    /// 保证位移总量完整执行。多余切片、多个动作块、不完整的块和尾随文本都会被拒绝。
    /// </summary>
    /// <exception cref="ActionParseException">输出不符合协议。</exception>
    public static ParsedOutput Parse(string? raw)
    {
        if (raw is null)
        {
            throw new ActionParseException("Model output must be a string");
        }

        if (CountOccurrences(raw, ActionStart) != 1 || CountOccurrences(raw, ActionEnd) != 1)
        {
            throw new ActionParseException("Model output must contain exactly one complete action block");
        }

        // thought, _, remainder = raw.partition(START)
        var startIndex = raw.IndexOf(ActionStart, StringComparison.Ordinal);
        var thought = raw[..startIndex];
        var remainder = raw[(startIndex + ActionStart.Length)..];

        // body, end_marker, trailing = remainder.partition(END)
        var endIndex = remainder.IndexOf(ActionEnd, StringComparison.Ordinal);
        if (endIndex < 0 || remainder[(endIndex + ActionEnd.Length)..].Trim().Length > 0)
        {
            throw new ActionParseException("Action block must end with <|action_end|> and no trailing text");
        }

        var body = remainder[..endIndex];
        var parts = body.Split(ActionSeparator);
        var sliceCount = parts.Length - 1;
        if (sliceCount < 1 || sliceCount > ActionTiming.NumChunk)
        {
            throw new ActionParseException(
                $"Action block must contain between 1 and {ActionTiming.NumChunk} keyboard slices");
        }

        var (dx, dy, wheel) = ParseMouse(parts[0]);

        // 缺少的键盘切片不按键，但仍分担 X/Y 位移，保证整批位移总量完整执行。
        var keyboards = new List<IReadOnlyList<string>>(ActionTiming.NumChunk);
        for (var index = 1; index < parts.Length; index++)
        {
            keyboards.Add(ParseKeyboard(parts[index]));
        }

        while (keyboards.Count < ActionTiming.NumChunk)
        {
            keyboards.Add([]);
        }

        var dxs = SplitEvenly(dx, ActionTiming.NumChunk);
        var dys = SplitEvenly(dy, ActionTiming.NumChunk);
        // 滚轮只分配到模型给出的切片上，其余切片为 0。
        var scrolls = new int[ActionTiming.NumChunk];
        SplitEvenly(wheel, sliceCount).CopyTo(scrolls, 0);

        var actions = new ActionSlice[ActionTiming.NumChunk];
        for (var index = 0; index < ActionTiming.NumChunk; index++)
        {
            actions[index] = new ActionSlice(dxs[index], dys[index], scrolls[index], keyboards[index]);
        }

        var cleanThought = StripQwenThinking(thought)
            .Replace("<|im_start|>", string.Empty, StringComparison.Ordinal)
            .Replace(ThoughtStart, string.Empty, StringComparison.Ordinal)
            .Replace(ThoughtEnd, string.Empty, StringComparison.Ordinal)
            .Trim();
        return new ParsedOutput(cleanThought, actions);
    }

    /// <summary>
    /// 解析一个切片中空白分隔的按键名（原版 <c>parse_keyboard</c>）。
    /// </summary>
    public static IReadOnlyList<string> ParseKeyboard(string keyboard)
    {
        var names = keyboard.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var keys = new string[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            keys[index] = KeyNames.Canonical(names[index]);
        }

        return keys;
    }

    /// <summary>
    /// 判断思考段（动作块之前的文本）是否带有思考标记，用于判断本步是否发生了思考。
    /// </summary>
    public static bool HasThoughtMarker(string rawOutput)
    {
        var startIndex = rawOutput.IndexOf(ActionStart, StringComparison.Ordinal);
        var prefix = startIndex < 0 ? rawOutput : rawOutput[..startIndex];
        return prefix.Contains(ThoughtStart, StringComparison.Ordinal);
    }

    /// <summary>
    /// 解析鼠标字段：恰好三个整数 dx dy wheel，并检查上下限（原版 <c>_mouse_components</c>）。
    /// </summary>
    private static (int Dx, int Dy, int Wheel) ParseMouse(string text)
    {
        var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length != 3 || !tokens.All(IsInteger))
        {
            throw new ActionParseException("Mouse action must contain exactly three integers: dx dy wheel");
        }

        string[] names = ["dx", "dy", "wheel"];
        int[] limits = [MaxMouseDelta, MaxMouseDelta, MaxWheelDelta];
        var values = new int[3];
        for (var index = 0; index < 3; index++)
        {
            // 超出 long 范围的整数同样属于越界，与原版的报错一致。
            if (!long.TryParse(tokens[index], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) || value < -limits[index] || value > limits[index])
            {
                throw new ActionParseException(
                    $"Mouse {names[index]} must be between {-limits[index]} and {limits[index]}");
            }

            values[index] = (int)value;
        }

        return (values[0], values[1], values[2]);
    }

    /// <summary>判断是否为 <c>[+-]?[0-9]+</c> 形式的整数。</summary>
    private static bool IsInteger(string token)
    {
        var start = token[0] is '+' or '-' ? 1 : 0;
        if (start == token.Length)
        {
            return false;
        }

        for (var index = start; index < token.Length; index++)
        {
            if (token[index] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 去掉 Qwen 原生的思考通道（原版 <c>_strip_qwen_thinking</c>）。
    /// 非思考模板仍会预填空的 think 块；旧模板可能只有开标签，其后的内容都是原生思考而非自定义思考。
    /// </summary>
    private static string StripQwenThinking(string text)
    {
        text = QwenThinkBlock().Replace(text, string.Empty);
        var openIndex = text.LastIndexOf("<think>", StringComparison.Ordinal);
        if (openIndex >= 0)
        {
            text = text[..openIndex];
        }

        return text.Replace("</think>", string.Empty, StringComparison.Ordinal);
    }

    /// <summary>统计不重叠出现次数（与 Python <c>str.count</c> 一致）。</summary>
    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    /// <summary>非贪婪匹配完整的 think 块，跨行。</summary>
    [GeneratedRegex("<think>.*?</think>", RegexOptions.Singleline)]
    private static partial Regex QwenThinkBlock();
}
