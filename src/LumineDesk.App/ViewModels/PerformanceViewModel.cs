using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using LumineDesk.App.Localization;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 性能统计页：每 250 ms 拉取遥测快照，显示关键指标、全链路各阶段耗时，以及暂停和动作交接的统计。
/// </summary>
public sealed partial class PerformanceViewModel : ObservableObject
{
    /// <summary>遥测汇总。</summary>
    private readonly TelemetryHub _hub;

    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>已显示的快照版本。</summary>
    private long _version = -1;

    /// <summary>端到端耗时的中位数。</summary>
    [ObservableProperty]
    private string _endToEndText = "—";

    /// <summary>推理往返的中位数。</summary>
    [ObservableProperty]
    private string _inferenceText = "—";

    /// <summary>实际观察频率（次/秒）。</summary>
    [ObservableProperty]
    private string _rateText = "—";

    /// <summary>推理往返超过一批动作时长（200 ms）的比例。</summary>
    [ObservableProperty]
    private string _overBudgetText = "—";

    /// <summary>创建性能统计页。</summary>
    public PerformanceViewModel(TelemetryHub hub, Translator translator)
    {
        _hub = hub;
        _translator = translator;
        foreach (var metric in Enum.GetValues<TelemetryMetric>())
        {
            Metrics.Add(new MetricRow(metric, translator));
        }

        // 切换语言：暂停和交接统计按新语言重新生成。
        translator.LanguageChanged += (_, _) =>
        {
            _version = -1;
            Poll();
        };

        Poll();
        new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Poll(),
            Dispatcher.CurrentDispatcher).Start();
    }

    /// <summary>各阶段耗时（原地更新）。</summary>
    public ObservableCollection<MetricRow> Metrics { get; } = [];

    /// <summary>暂停统计。</summary>
    public ObservableCollection<StatRow> Pauses { get; } = [];

    /// <summary>交接结果统计。</summary>
    public ObservableCollection<StatRow> Continuity { get; } = [];

    /// <summary>读取最新快照，版本没变时跳过。</summary>
    internal void Poll()
    {
        var snapshot = _hub.Snapshot();
        if (snapshot.Version == _version)
        {
            return;
        }

        _version = snapshot.Version;

        // 1. 关键指标。
        var metrics = snapshot.Metrics;
        EndToEndText = Median(metrics.GetValueOrDefault(TelemetryMetric.EndToEnd));
        InferenceText = Median(metrics.GetValueOrDefault(TelemetryMetric.Inference));
        RateText = snapshot.ObservationRateHz is { } rate ? $"{rate:F1}" : "—";
        OverBudgetText = snapshot.InferenceOverBudget is { } ratio ? $"{ratio * 100:F0}%" : "—";

        // 2. 各阶段耗时。
        foreach (var row in Metrics)
        {
            row.Update(metrics.GetValueOrDefault(row.Metric));
        }

        // 3. 暂停与交接。
        Pauses.Clear();
        foreach (var (state, pause) in snapshot.Pauses.OrderBy(pair => pair.Key))
        {
            Pauses.Add(new StatRow(DisplayNames.Of(_translator, state),
                _translator.Format("performance.pauseValue", pause.Count, pause.TotalSeconds)));
        }

        Continuity.Clear();
        foreach (var (reason, count) in snapshot.ContinuityReasons.OrderByDescending(pair => pair.Value))
        {
            Continuity.Add(new StatRow(reason, count.ToString()));
        }
    }

    /// <summary>中位数文本，没有样本时为 “—”。</summary>
    private static string Median(MetricSummary? summary) => summary is null ? "—" : SnapshotText.Ms(summary.P50);
}
