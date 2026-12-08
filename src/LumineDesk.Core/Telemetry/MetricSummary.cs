namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 一项耗时的统计（毫秒）：最近一次，以及滑动窗口内的 P50、P95、最大值。
/// </summary>
/// <param name="Last">最近一次。</param>
/// <param name="P50">中位数。</param>
/// <param name="P95">95 分位。</param>
/// <param name="Max">最大值。</param>
/// <param name="Count">窗口内样本数。</param>
public sealed record MetricSummary(double Last, double P50, double P95, double Max, int Count);
