namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 最近若干步的摘要，供界面增量读取。非线程安全，由 <see cref="TelemetryHub"/> 加锁使用。
/// </summary>
public sealed class StepHistory
{
    /// <summary>环形缓冲。</summary>
    private readonly StepRow?[] _rows;

    /// <summary>本会话已加入的行数（也是最新一行的序号）。</summary>
    private long _total;

    /// <summary>创建历史。</summary>
    /// <param name="capacity">最多保留的行数。</param>
    public StepHistory(int capacity = 2000)
    {
        _rows = new StepRow?[capacity];
    }

    /// <summary>会话代号：每次清空加一，界面据此判断是否需要清空已显示的行。</summary>
    public long Generation { get; private set; }

    /// <summary>下一行的序号。</summary>
    public long NextSequence => _total + 1;

    /// <summary>加入一行，行的序号必须为 <see cref="NextSequence"/>。</summary>
    public void Add(StepRow row)
    {
        _total = row.Sequence;
        _rows[_total % _rows.Length] = row;
    }

    /// <summary>清空（新会话）。</summary>
    public void Clear()
    {
        Array.Clear(_rows);
        _total = 0;
        Generation++;
    }

    /// <summary>读取序号大于 <paramref name="after"/> 的行。</summary>
    public IReadOnlyList<StepRow> ReadAfter(long after, out long latest)
    {
        latest = _total;
        var first = Math.Max(after + 1, _total - _rows.Length + 1);
        if (first > _total)
        {
            return [];
        }

        var result = new StepRow[_total - first + 1];
        for (var sequence = first; sequence <= _total; sequence++)
        {
            result[sequence - first] = _rows[sequence % _rows.Length]!;
        }

        return result;
    }
}
