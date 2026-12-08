using LumineDesk.Core.Ports;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Infrastructure.Logging;

/// <summary>
/// 创建 JSONL 执行日志，文件名与原版相同：general_game_async_&lt;时间戳&gt;.jsonl。
/// </summary>
public sealed class RunLogFactory(ILoggerFactory loggerFactory) : IRunLogFactory
{
    /// <inheritdoc />
    public IRunLog Create(string directory, out string path)
    {
        Directory.CreateDirectory(directory);
        path = Path.GetFullPath(Path.Combine(directory, $"general_game_async_{DateTime.Now:yyyyMMdd_HHmmss_ffffff}.jsonl"));
        return new JsonlRunLog(path, loggerFactory.CreateLogger<JsonlRunLog>());
    }
}
