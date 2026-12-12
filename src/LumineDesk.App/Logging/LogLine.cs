namespace LumineDesk.App.Logging;

/// <summary>界面显示的一行日志。</summary>
/// <param name="Sequence">序号，从 1 开始递增。</param>
/// <param name="Time">本地时间。</param>
/// <param name="Level">级别缩写（INF、WRN、ERR 等）。</param>
/// <param name="Message">渲染后的消息。</param>
public sealed record LogLine(long Sequence, DateTime Time, string Level, string Message)
{
    /// <summary>是否为警告或错误。</summary>
    public bool IsWarning => Level is "WRN" or "ERR" or "FTL";

    /// <summary>显示文本。</summary>
    public string Text => $"{Time:HH:mm:ss.fff} [{Level}] {Message}";
}
