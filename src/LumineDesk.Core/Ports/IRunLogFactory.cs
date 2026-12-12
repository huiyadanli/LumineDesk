namespace LumineDesk.Core.Ports;

/// <summary>
/// 创建执行日志（Infrastructure 实现）。
/// </summary>
public interface IRunLogFactory
{
    /// <summary>
    /// 在目录下创建一个新的 JSONL 日志，文件名带时间戳。创建前删除较早的运行，使包括新日志在内最多保留 <paramref name="maxRuns"/> 次运行。
    /// </summary>
    /// <param name="directory">日志目录。</param>
    /// <param name="maxRuns">保留的运行数，0 或负数表示不清理。</param>
    /// <param name="path">实际的日志文件路径。</param>
    IRunLog Create(string directory, int maxRuns, out string path);
}
