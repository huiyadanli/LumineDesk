using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Prompts;

/// <summary>
/// 拼接 system prompt（原版 <c>cli.py</c> 的 <c>load_prompt</c> / <c>build_system_prompt</c>）。
/// prompts/games/&lt;game&gt;.txt 是两种模式共用的正文，prompts/modes/&lt;mode&gt;[.en].txt 提供模式相关的结尾。
/// </summary>
public static class SystemPromptBuilder
{
    /// <summary>指令占位符。</summary>
    public const string InstructionPlaceholder = "<instruction>";

    /// <summary>思考历史轮数占位符。</summary>
    public const string HistoryRoundsPlaceholder = "<history_rounds>";

    /// <summary>
    /// 提示词语言：游戏名以 "_en" 或 "-en" 结尾时为 "en"，否则为 "zh"。
    /// </summary>
    public static string Language(string game) =>
        game.EndsWith("_en", StringComparison.Ordinal) || game.EndsWith("-en", StringComparison.Ordinal) ? "en" : "zh";

    /// <summary>模式结尾的文件名：中文为 &lt;mode&gt;.txt，其他语言为 &lt;mode&gt;.&lt;lang&gt;.txt。</summary>
    public static string ModeFileName(ModelMode mode, string game)
    {
        var language = Language(game);
        var suffix = language == "zh" ? string.Empty : $".{language}";
        return $"{mode.ToProtocolName()}{suffix}.txt";
    }

    /// <summary>
    /// 把游戏正文与模式结尾拼成完整模板：正文去掉末尾空白，空一行，再接去掉首尾空白的结尾。
    /// </summary>
    /// <exception cref="ArgumentException">正文为空。</exception>
    public static string Compose(string gameBody, string modeEnding)
    {
        var body = gameBody.TrimEnd();
        if (body.Length == 0)
        {
            throw new ArgumentException("Empty system prompt");
        }

        return body + "\n\n" + modeEnding.Trim();
    }

    /// <summary>
    /// 填充模板中的运行时占位符。
    /// </summary>
    /// <param name="template">完整模板。</param>
    /// <param name="instruction">任务指令。</param>
    /// <param name="historyRounds">服务端报告的 reasoning_history_rounds。</param>
    /// <exception cref="ArgumentException">缺少 &lt;instruction&gt;，或模板需要历史轮数而服务端没有报告。</exception>
    public static string Fill(string template, string instruction, int? historyRounds)
    {
        if (!template.Contains(InstructionPlaceholder, StringComparison.Ordinal))
        {
            throw new ArgumentException("System prompt template is missing the <instruction> placeholder");
        }

        if (template.Contains(HistoryRoundsPlaceholder, StringComparison.Ordinal))
        {
            if (historyRounds is null)
            {
                throw new ArgumentException(
                    "Template contains <history_rounds>, but the server did not report reasoning_history_rounds");
            }

            template = template.Replace(HistoryRoundsPlaceholder, historyRounds.Value.ToString(), StringComparison.Ordinal);
        }

        return template.Replace(InstructionPlaceholder, instruction, StringComparison.Ordinal);
    }
}
