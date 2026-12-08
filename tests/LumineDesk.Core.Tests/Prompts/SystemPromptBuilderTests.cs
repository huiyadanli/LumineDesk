using LumineDesk.Core.Ports;
using LumineDesk.Core.Prompts;

namespace LumineDesk.Core.Tests.Prompts;

/// <summary>system prompt 拼接。</summary>
public class SystemPromptBuilderTests
{
    /// <summary>名称以 _en / -en 结尾的游戏使用英文结尾。</summary>
    [Theory]
    [InlineData("genshin_impact_cn", ModelMode.Reasoning, "reasoning.txt")]
    [InlineData("genshin_impact_en", ModelMode.Reasoning, "reasoning.en.txt")]
    [InlineData("my-game-en", ModelMode.Instant, "instant.en.txt")]
    [InlineData("english", ModelMode.Instant, "instant.txt")]
    public void ModeFileName_DependsOnLanguage(string game, ModelMode mode, string expected)
    {
        Assert.Equal(expected, SystemPromptBuilder.ModeFileName(mode, game));
    }

    /// <summary>正文去尾部空白、空一行、结尾去首尾空白；再替换占位符。</summary>
    [Fact]
    public void ComposeAndFill()
    {
        var template = SystemPromptBuilder.Compose("正文\n\n  ", "\n**目标**\n<instruction>\n最多 <history_rounds> 轮\n");
        Assert.Equal("正文\n\n**目标**\n<instruction>\n最多 <history_rounds> 轮", template);
        Assert.Equal("正文\n\n**目标**\n打怪\n最多 15 轮", SystemPromptBuilder.Fill(template, "打怪", 15));
    }

    /// <summary>缺少指令占位符、正文为空、缺少历史轮数时报错。</summary>
    [Fact]
    public void RejectsInvalidTemplates()
    {
        Assert.Throws<ArgumentException>(() => SystemPromptBuilder.Compose("  \n", "x"));
        Assert.Throws<ArgumentException>(() => SystemPromptBuilder.Fill("no placeholder", "x", 1));
        Assert.Throws<ArgumentException>(() => SystemPromptBuilder.Fill("<instruction> <history_rounds>", "x", null));
        Assert.Equal("x", SystemPromptBuilder.Fill("<instruction>", "x", null));
    }
}
