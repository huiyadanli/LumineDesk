using System.Text.Json.Nodes;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Tests.Protocol;

/// <summary>动作协议解析。</summary>
public class ActionProtocolTests
{
    /// <summary>原版 parse_output 生成的期望结果。</summary>
    public static IEnumerable<object[]> GoldenCases()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", "parse_output_golden.json");
        var cases = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
        for (var index = 0; index < cases.Count; index++)
        {
            yield return [index];
        }
    }

    /// <summary>每条语料的解析结果与原版完全一致（成功时比较思考和全部切片，失败时都报错）。</summary>
    [Theory]
    [MemberData(nameof(GoldenCases))]
    public void Parse_MatchesOriginalImplementation(int index)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", "parse_output_golden.json");
        var expected = JsonNode.Parse(File.ReadAllText(path))!.AsArray()[index]!.AsObject();
        var raw = expected["raw"]!.GetValue<string>();

        if (expected.ContainsKey("error"))
        {
            Assert.Throws<ActionParseException>(() => ActionProtocol.Parse(raw));
            return;
        }

        var parsed = ActionProtocol.Parse(raw);
        Assert.Equal(expected["thought"]!.GetValue<string>(), parsed.Thought);
        var actual = ActionSlice.ToJson(parsed.Actions);
        Assert.True(JsonNode.DeepEquals(expected["actions"], actual),
            $"expected {expected["actions"]!.ToJsonString()} but got {actual.ToJsonString()}");
    }

    /// <summary>余数逐个分给前面的切片，总和不变。</summary>
    [Theory]
    [InlineData(100, 6, new[] { 17, 17, 17, 17, 16, 16 })]
    [InlineData(-5, 6, new[] { -1, -1, -1, -1, -1, 0 })]
    [InlineData(0, 6, new[] { 0, 0, 0, 0, 0, 0 })]
    [InlineData(7, 2, new[] { 4, 3 })]
    [InlineData(-10000, 6, new[] { -1667, -1667, -1667, -1667, -1666, -1666 })]
    public void SplitEvenly_DistributesRemainderToFirstSlices(int total, int count, int[] expected)
    {
        var result = ActionProtocol.SplitEvenly(total, count);
        Assert.Equal(expected, result);
        Assert.Equal(total, result.Sum());
    }

    /// <summary>空批次固定 6 个空切片。</summary>
    [Fact]
    public void EmptyBatch_HasSixEmptySlices()
    {
        var batch = ActionProtocol.EmptyBatch();
        Assert.Equal(ActionTiming.NumChunk, batch.Count);
        Assert.All(batch, slice => Assert.Equal(ActionSlice.Empty, slice));
    }

    /// <summary>只有动作块之前的思考标记才算思考。</summary>
    [Theory]
    [InlineData("<|thought_start|><|thought_end|><|action_start|>0 0 0<|action_sep|><|action_end|>", true)]
    [InlineData("<|action_start|>0 0 0<|action_sep|><|thought_start|><|action_end|>", false)]
    [InlineData("<|thought_start|>no action", true)]
    [InlineData("", false)]
    public void HasThoughtMarker_ChecksOnlyTextBeforeActionBlock(string raw, bool expected)
    {
        Assert.Equal(expected, ActionProtocol.HasThoughtMarker(raw));
    }

    /// <summary>按键名大小写不敏感，规范名字母小写、鼠标键大写。</summary>
    [Theory]
    [InlineData("W", "w")]
    [InlineData("lb", "LMB")]
    [InlineData("LMB", "LMB")]
    [InlineData("Escape", "esc")]
    [InlineData("RAlt", "altright")]
    [InlineData("One", "1")]
    [InlineData("caps", "capslock")]
    public void Canonical_MapsProtocolNames(string name, string expected)
    {
        Assert.Equal(expected, KeyNames.Canonical(name));
    }
}
