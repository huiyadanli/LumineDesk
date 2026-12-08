namespace LumineDesk.Core.Ports;

/// <summary>
/// 创建执行日志（Infrastructure 实现）。
/// </summary>
public interface IRunLogFactory
{
    /// <summary>在目录下创建一个新的 JSONL 日志，文件名带时间戳。</summary>
    /// <param name="directory">日志目录。</param>
    /// <param name="path">实际的日志文件路径。</param>
    IRunLog Create(string directory, out string path);
}
