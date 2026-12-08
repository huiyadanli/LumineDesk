using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using LumineDesk.App.Localization;
using LumineDesk.App.ViewModels;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Protocol;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.Overlay;

/// <summary>
/// 遮罩显示的数据，由 <see cref="OverlayController"/> 每 100 ms 用快照更新。
/// </summary>
public sealed partial class OverlayViewModel : ObservableObject
{
    /// <summary>折线图宽度（DIP）。</summary>
    public const double SparklineWidth = 300;

    /// <summary>折线图高度（DIP）。</summary>
    public const double SparklineHeight = 36;

    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>已应用的快照版本。</summary>
    private long _version = -1;

    /// <summary>创建遮罩数据。</summary>
    /// <param name="translator">翻译；切换语言后下一次 <see cref="Apply"/> 按新语言重新生成全部文字。</param>
    public OverlayViewModel(Translator translator)
    {
        _translator = translator;
        translator.LanguageChanged += (_, _) => _version = -1;
    }

    /// <summary>是否为详细档位。</summary>
    [ObservableProperty]
    private bool _isDetailed;

    /// <summary>面板宽度（DIP）。</summary>
    [ObservableProperty]
    private double _panelWidth = 340;

    /// <summary>背景画刷（含不透明度）。</summary>
    [ObservableProperty]
    private Brush _background = Brushes.Black;

    /// <summary>运行状态。</summary>
    [ObservableProperty]
    private string _stateText = string.Empty;

    /// <summary>状态颜色。</summary>
    [ObservableProperty]
    private string _stateColor = "#FFB0BEC5";

    /// <summary>持续时长、倒计时、说明。</summary>
    [ObservableProperty]
    private string? _stateDetail;

    /// <summary>服务端模式。</summary>
    [ObservableProperty]
    private string? _modeText;

    /// <summary>步数、运行时长、观察频率。</summary>
    [ObservableProperty]
    private string _progressText = string.Empty;

    /// <summary>最新思考的标题（步号、几秒前）；还没有思考时为分区名。</summary>
    [ObservableProperty]
    private string? _thoughtHeader;

    /// <summary>最新思考。</summary>
    [ObservableProperty]
    private string? _thoughtText;

    /// <summary>距上次思考的步数和强制思考倒计时。</summary>
    [ObservableProperty]
    private string? _thinkingText;

    /// <summary>当前动作。</summary>
    [ObservableProperty]
    private string? _actionText;

    /// <summary>6 个切片的按键。</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _sliceCells = [];

    /// <summary>最近一次动作交接。</summary>
    [ObservableProperty]
    private string? _continuityText;

    /// <summary>主要延迟（一行）。</summary>
    [ObservableProperty]
    private string _latencyText = string.Empty;

    /// <summary>延迟分解（详细档位）。</summary>
    [ObservableProperty]
    private string _latencyBreakdown = string.Empty;

    /// <summary>端到端耗时折线。</summary>
    [ObservableProperty]
    private PointCollection _sparkline = [];

    /// <summary>200 ms 预算线的纵坐标。</summary>
    [ObservableProperty]
    private double _budgetLineY = SparklineHeight;

    /// <summary>折线图的说明。</summary>
    [ObservableProperty]
    private string? _sparklineText;

    /// <summary>上下文占用。</summary>
    [ObservableProperty]
    private string _contextText = string.Empty;

    /// <summary>上下文占用比例（0~100）。</summary>
    [ObservableProperty]
    private double _contextPercent;

    /// <summary>健康数据（详细档位）。</summary>
    [ObservableProperty]
    private string _healthText = string.Empty;

    /// <summary>最近一次错误。</summary>
    [ObservableProperty]
    private string? _errorText;

    /// <summary>用快照更新。版本未变时只更新与时间有关的文本。</summary>
    /// <param name="snapshot">快照。</param>
    /// <param name="settings">遮罩设置。</param>
    /// <param name="unixNow">当前 Unix 时间。</param>
    /// <param name="monotonicNow">当前单调时间。</param>
    public void Apply(TelemetrySnapshot snapshot, OverlaySettings settings, double unixNow, double monotonicNow)
    {
        IsDetailed = settings.Mode == OverlayMode.Detailed;
        PanelWidth = IsDetailed ? 460 : 340;
        var alpha = (byte)Math.Round(Math.Clamp(settings.Opacity, 0.3, 1.0) * 255);
        if (Background is not SolidColorBrush { Color.A: var current } || current != alpha)
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha, 0x12, 0x16, 0x1C));
            brush.Freeze();
            Background = brush;
        }

        var t = _translator;
        StateDetail = SnapshotText.StateDetail(t, snapshot, unixNow, monotonicNow);
        var runtime = snapshot.SessionStartedUnix is { } started ? SnapshotText.Duration(unixNow - started) : "—";
        var rate = snapshot.ObservationRateHz is { } hz ? $"{hz:F1} Hz" : "—";
        ProgressText = t.Format("overlay.progress", snapshot.Counters.Steps, runtime, rate);
        ThoughtHeader = snapshot.Thoughts.Count > 0
            ? t.Format("overlay.thoughtTitle", snapshot.Thoughts[0].ObservationIndex,
                Math.Max(0, unixNow - snapshot.Thoughts[0].ReceivedAtUnix))
            : t.Get("overlay.reasoning");

        if (snapshot.Version == _version)
        {
            return;
        }

        _version = snapshot.Version;
        StateText = DisplayNames.Of(t, snapshot.Status.State);
        StateColor = SnapshotText.StateColor(snapshot.Status.State);
        ModeText = snapshot.Session is { } session ? DisplayNames.Of(t, session.Mode) : null;
        ThoughtText = snapshot.Thoughts.Count > 0 ? snapshot.Thoughts[0].Text : t.Get("overlay.noThought");
        ThinkingText = Thinking(snapshot);
        ActionText = snapshot.CurrentAction is { } action ? $"#{snapshot.CurrentActionIndex} {action}" : "—";
        SliceCells = snapshot.CurrentSlices is { } slices ? slices.Select(Cell).ToArray() : [];
        ContinuityText = snapshot.LastContinuity is { } continuity ? t.Format("overlay.continuity", continuity) : null;
        UpdateLatency(snapshot);
        ContextText = SnapshotText.Context(t, snapshot.Context);
        ContextPercent = Math.Clamp((snapshot.Context.Fill ?? 0) * 100, 0, 100);
        HealthText = Health(snapshot);
        ErrorText = snapshot.LastError;
    }

    /// <summary>距上次思考的步数和强制思考倒计时（本地按步数估算）。</summary>
    private string? Thinking(TelemetrySnapshot snapshot)
    {
        if (snapshot.StepsSinceThought is not { } since)
        {
            return null;
        }

        var force = snapshot.Session?.ForceThinkingSteps ?? 0;
        return force > 0
            ? _translator.Format("overlay.thinkingForce", since, Math.Max(0, force - since))
            : _translator.Format("overlay.thinking", since);
    }

    /// <summary>一个切片的显示文本。</summary>
    private string Cell(ActionSlice slice)
    {
        var keys = slice.Keys.Count == 0 ? "—" : string.Join(' ', slice.Keys.Select(key => key.Length == 1 ? key.ToUpperInvariant() : key));
        return slice.HasMouse ? keys + " " + _translator.Get("overlay.mouse") : keys;
    }

    /// <summary>延迟文本和折线图。</summary>
    private void UpdateLatency(TelemetrySnapshot snapshot)
    {
        string Last(TelemetryMetric metric) => SnapshotText.Ms(snapshot.Metrics.GetValueOrDefault(metric)?.Last);
        string Stats(TelemetryMetric metric) => snapshot.Metrics.GetValueOrDefault(metric) is { } summary
            ? _translator.Format("overlay.stats", SnapshotText.Ms(summary.Last), SnapshotText.Ms(summary.P50),
                SnapshotText.Ms(summary.P95), SnapshotText.Ms(summary.Max))
            : "—";

        var t = _translator;
        LatencyText = t.Format("overlay.latency", Last(TelemetryMetric.EndToEnd), Last(TelemetryMetric.Inference));
        var overBudget = snapshot.InferenceOverBudget is { } fraction ? fraction.ToString("P0", t.Culture) : "—";
        LatencyBreakdown =
            t.Format("overlay.breakdown.endToEnd", Stats(TelemetryMetric.EndToEnd)) + "\n" +
            t.Format("overlay.breakdown.inference", Stats(TelemetryMetric.Inference)) + "\n" +
            t.Format("overlay.breakdown.server", Last(TelemetryMetric.ServerTotal), Last(TelemetryMetric.GpuWall),
                Last(TelemetryMetric.Network)) + "\n" +
            t.Format("overlay.breakdown.encode", Last(TelemetryMetric.FrameEncode), Last(TelemetryMetric.FrameResize),
                Last(TelemetryMetric.RequestEncode)) + "\n" +
            t.Format("overlay.breakdown.budget", overBudget, Last(TelemetryMetric.ActionOverrun),
                SnapshotText.Ms(snapshot.Metrics.GetValueOrDefault(TelemetryMetric.SliceDeviation)?.P95));

        var history = snapshot.EndToEndHistory;
        var scale = Math.Max(TelemetryHub.BatchBudgetMs * 1.5, history.Count == 0 ? 0 : history.Max());
        var points = new PointCollection(history.Count);
        for (var index = 0; index < history.Count; index++)
        {
            var x = history.Count == 1 ? SparklineWidth : index * SparklineWidth / (history.Count - 1);
            points.Add(new Point(x, SparklineHeight * (1 - Math.Clamp(history[index] / scale, 0, 1))));
        }

        points.Freeze();
        Sparkline = points;
        BudgetLineY = SparklineHeight * (1 - TelemetryHub.BatchBudgetMs / scale);
        SparklineText = history.Count == 0 ? null : t.Format("overlay.sparkline", history.Count, scale);
    }

    /// <summary>健康数据。</summary>
    private string Health(TelemetrySnapshot snapshot)
    {
        var t = _translator;
        string Pause(AgentState state) => snapshot.Pauses.TryGetValue(state, out var pause)
            ? t.Format("overlay.health.pause", t.Get($"overlay.health.{state}"), pause.Count, pause.TotalSeconds)
            : t.Format("overlay.health.pauseNone", t.Get($"overlay.health.{state}"));

        return t.Format("overlay.health.summary",
                   SnapshotText.Ms(snapshot.Metrics.GetValueOrDefault(TelemetryMetric.ObservationAge)?.Last),
                   snapshot.ConsecutiveInvalidActions, snapshot.Counters.InferenceErrors) + "\n" +
               string.Join(" · ", Pause(AgentState.UserTakeover), Pause(AgentState.FocusLost), Pause(AgentState.RetryBackoff),
                   Pause(AgentState.ContextReset));
    }
}
