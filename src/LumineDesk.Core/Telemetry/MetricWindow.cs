namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 固定容量的滑动窗口，计算分位数。非线程安全，由 <see cref="TelemetryHub"/> 加锁使用。
/// </summary>
public sealed class MetricWindow
{
    /// <summary>环形缓冲。</summary>
    private readonly double[] _values;

    /// <summary>下一个写入位置。</summary>
    private int _next;

    /// <summary>当前样本数。</summary>
    private int _count;

    /// <summary>最近一次的值。</summary>
    private double _last;

    /// <summary>创建窗口。</summary>
    public MetricWindow(int capacity = 200)
    {
        _values = new double[capacity];
    }

    /// <summary>加入一个样本，非有限值忽略。</summary>
    public void Add(double value)
    {
        if (!double.IsFinite(value))
        {
            return;
        }

        _values[_next] = value;
        _next = (_next + 1) % _values.Length;
        _count = Math.Min(_count + 1, _values.Length);
        _last = value;
    }

    /// <summary>当前统计，没有样本时为 null。</summary>
    public MetricSummary? Summarize()
    {
        if (_count == 0)
        {
            return null;
        }

        var sorted = new double[_count];
        Array.Copy(_values, sorted, _count);
        Array.Sort(sorted);
        return new MetricSummary(_last, Percentile(sorted, 0.50), Percentile(sorted, 0.95), sorted[^1], _count);
    }

    /// <summary>按时间顺序返回最近的至多 <paramref name="count"/> 个样本。</summary>
    public double[] Recent(int count)
    {
        var take = Math.Min(count, _count);
        var result = new double[take];
        for (var index = 0; index < take; index++)
        {
            var position = (_next - take + index + _values.Length) % _values.Length;
            result[index] = _values[position];
        }

        return result;
    }

    /// <summary>窗口内大于阈值的样本比例，没有样本时为 null。</summary>
    public double? FractionAbove(double threshold)
    {
        if (_count == 0)
        {
            return null;
        }

        var above = 0;
        for (var index = 0; index < _count; index++)
        {
            if (_values[index] > threshold)
            {
                above++;
            }
        }

        return (double)above / _count;
    }

    /// <summary>线性插值的分位数（与 numpy.percentile 默认方法相同）。</summary>
    public static double Percentile(double[] sorted, double fraction)
    {
        var position = (sorted.Length - 1) * fraction;
        var lower = (int)Math.Floor(position);
        var upper = Math.Min(lower + 1, sorted.Length - 1);
        return sorted[lower] + (sorted[upper] - sorted[lower]) * (position - lower);
    }
}
