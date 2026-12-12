using CommunityToolkit.Mvvm.ComponentModel;
using LumineDesk.App.Localization;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>耗时表中的一行，原地更新避免整表重建。</summary>
public sealed partial class MetricRow : ObservableObject
{
    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>创建一行。</summary>
    public MetricRow(TelemetryMetric metric, Translator translator)
    {
        Metric = metric;
        _translator = translator;
        translator.LanguageChanged += (_, _) => OnPropertyChanged(nameof(Name));
    }

    /// <summary>阶段。</summary>
    public TelemetryMetric Metric { get; }

    /// <summary>显示名（随语言变化）。</summary>
    public string Name => DisplayNames.Of(_translator, Metric);

    /// <summary>最近一次。</summary>
    [ObservableProperty]
    private string _last = "—";

    /// <summary>中位数。</summary>
    [ObservableProperty]
    private string _p50 = "—";

    /// <summary>95 分位。</summary>
    [ObservableProperty]
    private string _p95 = "—";

    /// <summary>最大值。</summary>
    [ObservableProperty]
    private string _max = "—";

    /// <summary>用统计更新，没有样本时显示 “—”。</summary>
    public void Update(MetricSummary? summary)
    {
        Last = SnapshotText.Ms(summary?.Last);
        P50 = SnapshotText.Ms(summary?.P50);
        P95 = SnapshotText.Ms(summary?.P95);
        Max = SnapshotText.Ms(summary?.Max);
    }
}
