namespace LumineDesk.App.Logging;

/// <summary>
/// 线程安全的日志环形缓冲。任意线程写入，界面按序号拉取新增的行，写入方从不等待界面。
/// </summary>
public sealed class UiLogBuffer
{
    /// <summary>保护缓冲。</summary>
    private readonly object _lock = new();

    /// <summary>环形缓冲。</summary>
    private readonly LogLine?[] _lines;

    /// <summary>已写入的总行数（也是最新一行的序号）。</summary>
    private long _total;

    /// <summary>创建缓冲。</summary>
    /// <param name="capacity">最多保留的行数。</param>
    public UiLogBuffer(int capacity = 2000)
    {
        _lines = new LogLine?[capacity];
    }

    /// <summary>写入一行。</summary>
    public void Add(DateTime time, string level, string message)
    {
        lock (_lock)
        {
            _total++;
            _lines[_total % _lines.Length] = new LogLine(_total, time, level, message);
        }
    }

    /// <summary>读取序号大于 <paramref name="after"/> 的行（最多一个缓冲的量）。</summary>
    /// <param name="after">已读到的序号。</param>
    /// <param name="latest">最新的序号。</param>
    public IReadOnlyList<LogLine> ReadAfter(long after, out long latest)
    {
        lock (_lock)
        {
            latest = _total;
            var first = Math.Max(after + 1, _total - _lines.Length + 1);
            if (first > _total)
            {
                return [];
            }

            var result = new LogLine[_total - first + 1];
            for (var sequence = first; sequence <= _total; sequence++)
            {
                result[sequence - first] = _lines[sequence % _lines.Length]!;
            }

            return result;
        }
    }
}
