using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using LumineDesk.App.Localization;
using LumineDesk.App.ViewModels;
using LumineDesk.Core.Application;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.Overlay;

/// <summary>
/// 遮罩显示的数据（设计 6.6），由 <see cref="OverlayController"/> 每 100 ms 用快照更新。
/// 标准档只回答三个问题：AI 在想什么（最近 3 条思考）、反应快不快（实时延迟）、正在做什么（当前动作）；
/// 详细档再加延迟分段、上下文数字和计数。异常时用横幅代替健康数据。
/// </summary>
public sealed partial class OverlayViewModel : ObservableObject
{
    /// <summary>标准档宽度（DIP）。真实思考常有一两百字，按每行约 30 个汉字确定。</summary>
    public const double StandardWidth = 400;

    /// <summary>详细档宽度（DIP），每行约 37 个汉字。</summary>
    public const double DetailedWidth = 480;

    /// <summary>标准档高度（DIP）。遮罩尺寸固定，内容变化不改变窗口大小，窗口不会跟着移动。</summary>
    public const double StandardHeight = 420;

    /// <summary>详细档高度（DIP）。</summary>
    public const double DetailedHeight = 560;

    /// <summary>标准档最新思考最多显示的行数（约 200 字）。</summary>
    public const int StandardThoughtLines = 7;

    /// <summary>详细档最新思考最多显示的行数（约 330 字）。</summary>
    public const int DetailedThoughtLines = 9;

    /// <summary>遮罩高度最多占游戏客户区高度的比例。</summary>
    public const double MaxHeightFraction = 0.45;

    /// <summary>高度下限（DIP），客户区很小时也保证状态、延迟和动作可见。</summary>
    public const double MinHeight = 240;

    /// <summary>单个动作切片格最多显示的按键数，多出的用 “…” 省略。</summary>
    public const int MaxKeysPerSlice = 2;

    /// <summary>正常结束后总结卡片显示的秒数。</summary>
    public const double SummarySeconds = 5;

    /// <summary>出错结束后错误卡片显示的秒数。</summary>
    public const double ErrorSeconds = 10;

    /// <summary>会话开始后热键提示显示的秒数。</summary>
    public const double HotkeySeconds = 10;

    /// <summary>上下文占用超过这个比例时细条变为琥珀色。</summary>
    public const double ContextWarning = 0.85;

    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>已应用的快照版本；切换语言或档位后置为 -1 以重新生成全部文字。</summary>
    private long _version = -1;

    /// <summary>上一次应用时的档位。</summary>
    private OverlayMode? _mode;

    /// <summary>按游戏客户区算出的高度上限（DIP）。</summary>
    private double _heightLimit = double.PositiveInfinity;

    /// <summary>创建遮罩数据。</summary>
    /// <param name="translator">翻译；切换语言后下一次 <see cref="Apply"/> 按新语言重新生成全部文字。</param>
    public OverlayViewModel(Translator translator)
    {
        _translator = translator;
        translator.LanguageChanged += (_, _) => _version = -1;
    }

    /// <summary>当前卡片。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLive), nameof(IsStarting), nameof(IsError), nameof(IsSummary), nameof(HasCard))]
    private OverlayCard _card;

    /// <summary>是否为详细档。</summary>
    [ObservableProperty]
    private bool _isDetailed;

    /// <summary>遮罩窗口宽度（DIP），只随档位变化。</summary>
    [ObservableProperty]
    private double _panelWidth = StandardWidth;

    /// <summary>遮罩窗口高度（DIP），只随档位和游戏客户区高度变化。</summary>
    [ObservableProperty]
    private double _panelHeight = StandardHeight;

    /// <summary>较小的卡片（启动中、错误、总结）在固定大小的窗口内靠哪一侧，与停靠位置一致。</summary>
    [ObservableProperty]
    private HorizontalAlignment _cardHorizontalAlignment = HorizontalAlignment.Left;

    /// <summary>较小的卡片在窗口内靠上还是靠下，与停靠位置一致。</summary>
    [ObservableProperty]
    private VerticalAlignment _cardVerticalAlignment = VerticalAlignment.Bottom;

    /// <summary>卡片背景（含用户设置的不透明度，只作用于背景）。</summary>
    [ObservableProperty]
    private Brush _background = Brushes.Black;

    /// <summary>状态短标签。</summary>
    [ObservableProperty]
    private string _stateLabel = string.Empty;

    /// <summary>状态颜色。</summary>
    [ObservableProperty]
    private Brush _stateBrush = HudPalette.Muted;

    /// <summary>服务端模式标签。</summary>
    [ObservableProperty]
    private string? _modeText;

    /// <summary>是否处于调试模式（模拟服务或模拟游戏）。</summary>
    [ObservableProperty]
    private bool _isDebug;

    /// <summary>右上角：运行时长 · 步数。</summary>
    [ObservableProperty]
    private string _metaText = string.Empty;

    /// <summary>上下文占用（0~1）。</summary>
    [ObservableProperty]
    private double _contextFill;

    /// <summary>上下文细条颜色。</summary>
    [ObservableProperty]
    private Brush _contextBrush = HudPalette.Think;

    /// <summary>详细档的上下文数字，如“12.3K / 32K · 思考历史 3/5 轮”。</summary>
    [ObservableProperty]
    private string? _contextText;

    /// <summary>端到端延迟（整数毫秒）。</summary>
    [ObservableProperty]
    private string _latencyText = "—";

    /// <summary>延迟颜色。</summary>
    [ObservableProperty]
    private Brush _latencyBrush = HudPalette.Muted;

    /// <summary>“推理 142 ms”。</summary>
    [ObservableProperty]
    private string _inferenceText = string.Empty;

    /// <summary>近几十步的端到端延迟。</summary>
    [ObservableProperty]
    private IReadOnlyList<double> _latencyHistory = [];

    /// <summary>延迟分段（详细档）。</summary>
    [ObservableProperty]
    private IReadOnlyList<StageSegment> _stages = [];

    /// <summary>“近 60 步 中位 182 · P95 240 · 超预算 12%”（详细档）。</summary>
    [ObservableProperty]
    private string? _statsText;

    /// <summary>是否显示思考块（即时模式没有思考时隐藏）。</summary>
    [ObservableProperty]
    private bool _hasThoughts;

    /// <summary>思考块标题后的相对时间和提示，如“3 秒前”。</summary>
    [ObservableProperty]
    private string? _thoughtMeta;

    /// <summary>最新一条思考。</summary>
    [ObservableProperty]
    private string? _latestThought;

    /// <summary>最新思考最多显示的行数；剩余空间不够时由 <see cref="LineClamp"/> 进一步按整行截断。</summary>
    [ObservableProperty]
    private int _latestThoughtMaxLines = StandardThoughtLines;

    /// <summary>较早的思考，每条最多两行。</summary>
    [ObservableProperty]
    private IReadOnlyList<ThoughtLine> _olderThoughts = [];

    /// <summary>当前一批动作的 6 个切片。</summary>
    [ObservableProperty]
    private IReadOnlyList<SliceCell> _slices = [];

    /// <summary>是否有正在执行的动作。</summary>
    [ObservableProperty]
    private bool _hasAction;

    /// <summary>这一批的鼠标合计方向箭头，没有位移时为 null。</summary>
    [ObservableProperty]
    private string? _mouseArrow;

    /// <summary>这一批的鼠标合计，如“+24, −6”，滚轮附在后面。</summary>
    [ObservableProperty]
    private string? _mouseText;

    /// <summary>详细档：按住的键与动作衔接。</summary>
    [ObservableProperty]
    private string? _actionDetail;

    /// <summary>详细档：重试、无效动作、接管、失焦、上下文重置的计数。</summary>
    [ObservableProperty]
    private string? _countersText;

    /// <summary>异常横幅，正常时为 null。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContentOpacity))]
    private string? _bannerText;

    /// <summary>错误卡片标题。</summary>
    [ObservableProperty]
    private string? _errorTitle;

    /// <summary>错误卡片建议。</summary>
    [ObservableProperty]
    private string? _errorAdvice;

    /// <summary>总结卡片。</summary>
    [ObservableProperty]
    private IReadOnlyList<SummaryTile> _summary = [];

    /// <summary>是否显示热键提示（会话开始后的前 10 秒）。</summary>
    [ObservableProperty]
    private bool _showHotkeys;

    /// <summary>是否显示运行中的 HUD。</summary>
    public bool IsLive => Card == OverlayCard.Live;

    /// <summary>是否显示启动中的胶囊。</summary>
    public bool IsStarting => Card == OverlayCard.Starting;

    /// <summary>是否显示错误卡片。</summary>
    public bool IsError => Card == OverlayCard.Error;

    /// <summary>是否显示总结卡片。</summary>
    public bool IsSummary => Card == OverlayCard.Summary;

    /// <summary>是否有需要显示的卡片。</summary>
    public bool HasCard => Card != OverlayCard.None;

    /// <summary>出现横幅时其余内容降到 60%。</summary>
    public double ContentOpacity => BannerText is null ? 1 : 0.6;

    /// <summary>用快照更新。版本未变时只更新与时间有关的文字。</summary>
    /// <param name="snapshot">快照。</param>
    /// <param name="settings">遮罩设置。</param>
    /// <param name="debug">调试选项（显示“调试”标记）。</param>
    /// <param name="unixNow">当前 Unix 时间。</param>
    /// <param name="monotonicNow">当前单调时间。</param>
    /// <param name="lastOutcome">最近一次会话的结果（错误卡片的说明），会话进行中为 null。</param>
    public void Apply(TelemetrySnapshot snapshot, OverlaySettings settings, DebugSettings debug, double unixNow, double monotonicNow,
        SessionOutcome? lastOutcome)
    {
        Card = ChooseCard(snapshot, unixNow);
        if (Card == OverlayCard.None)
        {
            return;
        }

        if (_mode != settings.Mode)
        {
            _mode = settings.Mode;
            _version = -1;
        }

        IsDetailed = settings.Mode == OverlayMode.Detailed;
        PanelWidth = IsDetailed ? DetailedWidth : StandardWidth;
        UpdateHeight();
        CardHorizontalAlignment = settings.Dock is OverlayDock.TopRight or OverlayDock.BottomRight
            ? HorizontalAlignment.Right
            : HorizontalAlignment.Left;
        CardVerticalAlignment = settings.Dock is OverlayDock.BottomLeft or OverlayDock.BottomRight
            ? VerticalAlignment.Bottom
            : VerticalAlignment.Top;
        LatestThoughtMaxLines = IsDetailed ? DetailedThoughtLines : StandardThoughtLines;
        UpdateBackground(settings.Opacity);
        IsDebug = debug.MockModelServer || debug.SimulateGame;

        var t = _translator;
        var state = snapshot.Status.State;
        var elapsed = snapshot.SessionStartedUnix is { } started ? SnapshotText.Duration(unixNow - started) : "0:00";
        MetaText = t.Format("overlay.meta", elapsed, snapshot.Counters.Steps);
        ShowHotkeys = snapshot.SessionStartedUnix is { } since && unixNow - since < HotkeySeconds;
        BannerText = state == AgentState.Failed ? null : SnapshotText.Banner(t, snapshot, monotonicNow);
        UpdateThoughtTimes(snapshot, unixNow);

        if (Card == OverlayCard.Error)
        {
            var failure = lastOutcome is { End: SessionEnd.Failed } outcome
                ? FailureInfo.Describe(t, outcome.FailureKind, outcome.Error?.Message)
                : FailureInfo.Describe(t, SessionFailureKind.Unknown, snapshot.Status.Message);
            ErrorTitle = failure.Title;
            ErrorAdvice = failure.Advice;
        }

        if (snapshot.Version == _version)
        {
            return;
        }

        _version = snapshot.Version;
        StateLabel = DisplayNames.Of(t, state);
        StateBrush = HudPalette.Of(SnapshotText.Tone(state));
        ModeText = snapshot.Session is { } session ? DisplayNames.Of(t, session.Mode) : null;
        UpdateContext(snapshot);
        UpdateLatency(snapshot);
        UpdateAction(snapshot);
        CountersText = IsDetailed ? Counters(snapshot) : null;
        if (Card == OverlayCard.Summary)
        {
            Summary = BuildSummary(snapshot);
        }
    }

    /// <summary>按游戏客户区设置高度上限，使遮罩不超过客户区高度的 45%。客户区大小不变时结果不变。</summary>
    /// <param name="clientHeightDip">游戏客户区高度（DIP）。</param>
    public void LimitHeight(double clientHeightDip)
    {
        _heightLimit = clientHeightDip > 0 ? clientHeightDip * MaxHeightFraction : double.PositiveInfinity;
        UpdateHeight();
    }

    /// <summary>按档位和上限计算固定高度。</summary>
    private void UpdateHeight() =>
        PanelHeight = Math.Max(MinHeight, Math.Min(IsDetailed ? DetailedHeight : StandardHeight, _heightLimit));

    /// <summary>
    /// 选择卡片：空闲不显示；启动中显示胶囊；运行和暂停显示 HUD；
    /// 出错结束显示错误卡片 10 秒；正常结束显示总结 5 秒。
    /// </summary>
    private static OverlayCard ChooseCard(TelemetrySnapshot snapshot, double unixNow)
    {
        var since = unixNow - snapshot.StatusSinceUnix;
        return snapshot.Status.State switch
        {
            AgentState.Starting => OverlayCard.Starting,
            AgentState.Failed => since < ErrorSeconds ? OverlayCard.Error : OverlayCard.None,
            AgentState.Stopped => snapshot.Session is not null && snapshot.SessionStartedUnix is { } started
                                  && started <= snapshot.StatusSinceUnix && since < SummarySeconds
                ? OverlayCard.Summary
                : OverlayCard.None,
            _ => OverlayCard.Live,
        };
    }

    /// <summary>背景不透明度变化时重建画刷。</summary>
    private void UpdateBackground(double opacity)
    {
        var alpha = (byte)Math.Round(Math.Clamp(opacity, 0.4, 0.95) * 255);
        if (Background is SolidColorBrush { Color.A: var current } && current == alpha)
        {
            return;
        }

        var brush = new SolidColorBrush(Color.FromArgb(alpha, 0x0E, 0x11, 0x16));
        brush.Freeze();
        Background = brush;
    }

    /// <summary>思考块：最新一条和较早几条（标准档共 3 条，详细档 5 条），相对时间每次刷新。</summary>
    private void UpdateThoughtTimes(TelemetrySnapshot snapshot, double unixNow)
    {
        var t = _translator;
        var thoughts = snapshot.Thoughts;
        HasThoughts = thoughts.Count > 0 || snapshot.Session?.Mode == ModelMode.Reasoning;
        if (thoughts.Count == 0)
        {
            LatestThought = t.Get("overlay.noThought");
            ThoughtMeta = null;
            OlderThoughts = [];
            return;
        }

        var latest = thoughts[0];
        LatestThought = latest.Text;
        var meta = SnapshotText.Ago(t, unixNow - latest.ReceivedAtUnix);
        if (IsDetailed && snapshot.StepsSinceThought is { } stepsSince)
        {
            meta += " · " + t.Format("overlay.stepsSinceThought", stepsSince);
            var force = snapshot.Session?.ForceThinkingSteps ?? 0;
            if (force > 0)
            {
                meta += " · " + t.Format("overlay.forceThinking", Math.Max(0, force - stepsSince));
            }
        }

        ThoughtMeta = meta;
        var count = IsDetailed ? 4 : 2;
        var older = thoughts.Skip(1).Take(count)
            .Select((entry, index) => new ThoughtLine(SnapshotText.Ago(t, unixNow - entry.ReceivedAtUnix),
                SingleLine(entry.Text), index switch { 0 => 1.0, 1 => 0.7, 2 => 0.55, _ => 0.45 }))
            .ToArray();
        if (!older.SequenceEqual(OlderThoughts))
        {
            OlderThoughts = older;
        }
    }

    /// <summary>上下文细条和详细档的数字。</summary>
    private void UpdateContext(TelemetrySnapshot snapshot)
    {
        var context = snapshot.Context;
        var fill = Math.Clamp(context.Fill ?? 0, 0, 1);
        ContextFill = fill;
        ContextBrush = fill > ContextWarning ? HudPalette.Warning : HudPalette.Think;
        if (!IsDetailed)
        {
            ContextText = null;
            return;
        }

        var parts = new List<string>();
        if (context.PromptTokens is { } prompt)
        {
            parts.Add(context.MaxLen is { } maxLen
                ? $"{SnapshotText.Tokens(prompt)} / {SnapshotText.Tokens(maxLen)}"
                : SnapshotText.Tokens(prompt));
        }

        if (context.HistoryRounds is { } rounds)
        {
            parts.Add(_translator.Format("overlay.historyRounds", rounds, context.HistoryRoundLimit?.ToString() ?? "?"));
        }

        if (context.ActionFrames is { } frames)
        {
            parts.Add(_translator.Format("overlay.actionFrames", frames, context.ActionWindowFrames?.ToString() ?? "?"));
        }

        ContextText = parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>延迟大数字、柱状图；详细档的分段和统计。</summary>
    private void UpdateLatency(TelemetrySnapshot snapshot)
    {
        var t = _translator;
        double? Last(TelemetryMetric metric) => snapshot.Metrics.GetValueOrDefault(metric)?.Last;
        var endToEnd = Last(TelemetryMetric.EndToEnd);
        LatencyText = SnapshotText.WholeMs(endToEnd);
        LatencyBrush = HudPalette.Of(SnapshotText.LatencyTone(endToEnd));
        InferenceText = t.Format("overlay.inference", SnapshotText.WholeMs(Last(TelemetryMetric.Inference)));
        LatencyHistory = snapshot.EndToEndHistory.ToArray();
        if (!IsDetailed)
        {
            Stages = [];
            StatsText = null;
            return;
        }

        var encode = (Last(TelemetryMetric.FrameResize) ?? 0) + (Last(TelemetryMetric.FrameEncode) ?? 0)
                     + (Last(TelemetryMetric.RequestEncode) ?? 0);
        StageSegment Stage(string key, double? value, Brush brush) =>
            new(t.Format(key, SnapshotText.WholeMs(value ?? 0)), value ?? 0, brush);
        Stages =
        [
            Stage("overlay.stage.age", Last(TelemetryMetric.ObservationAge), HudPalette.StageAge),
            Stage("overlay.stage.encode", encode, HudPalette.StageEncode),
            Stage("overlay.stage.network", Last(TelemetryMetric.Network), HudPalette.Think),
            Stage("overlay.stage.server", Last(TelemetryMetric.ServerTotal), HudPalette.Good),
            Stage("overlay.stage.queue", Last(TelemetryMetric.QueueWait), HudPalette.Warning),
        ];
        if (snapshot.Metrics.GetValueOrDefault(TelemetryMetric.EndToEnd) is { } summary)
        {
            var over = snapshot.InferenceOverBudget is { } fraction ? fraction.ToString("P0", t.Culture) : "—";
            StatsText = t.Format("overlay.stats", summary.Count, SnapshotText.WholeMs(summary.P50), SnapshotText.WholeMs(summary.P95),
                over);
        }
        else
        {
            StatsText = null;
        }
    }

    /// <summary>当前一批动作：6 个切片格、鼠标合计；详细档加按住的键和动作衔接。</summary>
    private void UpdateAction(TelemetrySnapshot snapshot)
    {
        var t = _translator;
        if (snapshot.CurrentSlices is not { Count: > 0 } slices)
        {
            HasAction = false;
            Slices = [];
            MouseArrow = null;
            MouseText = null;
            ActionDetail = null;
            return;
        }

        HasAction = true;
        Slices = slices.Select(slice => new SliceCell(SliceKeys(t, slice.Keys),
            SnapshotText.Arrow(slice.Dx, slice.Dy),
            slice.Keys.Count == 0 && !slice.HasMouse)).ToArray();
        var dx = slices.Sum(slice => slice.Dx);
        var dy = slices.Sum(slice => slice.Dy);
        var wheel = slices.Sum(slice => slice.Wheel);
        MouseArrow = SnapshotText.Arrow(dx, dy);
        var parts = new List<string>();
        if (dx != 0 || dy != 0)
        {
            parts.Add($"{Signed(dx)}, {Signed(dy)}");
        }

        if (wheel != 0)
        {
            parts.Add(t.Format("overlay.wheel", Signed(wheel)));
        }

        MouseText = parts.Count == 0 ? null : string.Join(" · ", parts);
        if (!IsDetailed)
        {
            ActionDetail = null;
            return;
        }

        var details = new List<string>();
        if (slices[^1].Keys.Count > 0)
        {
            details.Add(t.Format("overlay.holding",
                string.Join(t.Get("common.keySeparator"), slices[^1].Keys.Select(key => SnapshotText.KeyLabel(t, key)))));
        }

        if (snapshot.LastContinuity is { } continuity)
        {
            details.Add(t.Format("overlay.continuity", continuity));
        }

        ActionDetail = details.Count == 0 ? null : string.Join(" · ", details);
    }

    /// <summary>详细档底部的计数。</summary>
    private string Counters(TelemetrySnapshot snapshot)
    {
        int Count(AgentState state) => snapshot.Pauses.GetValueOrDefault(state)?.Count ?? 0;
        return _translator.Format("overlay.counters", Count(AgentState.RetryBackoff), snapshot.Counters.InferenceErrors,
            Count(AgentState.UserTakeover), Count(AgentState.FocusLost), snapshot.Counters.ContextResets);
    }

    /// <summary>总结卡片：时长、步数、中位延迟、思考次数。</summary>
    private IReadOnlyList<SummaryTile> BuildSummary(TelemetrySnapshot snapshot)
    {
        var t = _translator;
        var duration = snapshot.SessionStartedUnix is { } started ? snapshot.StatusSinceUnix - started : 0;
        var latency = snapshot.Metrics.GetValueOrDefault(TelemetryMetric.EndToEnd)?.P50;
        return
        [
            new SummaryTile(t.Get("summary.duration"), SnapshotText.Duration(duration), HudPalette.Text),
            new SummaryTile(t.Get("summary.steps"), snapshot.Counters.Steps.ToString("N0", t.Culture), HudPalette.Text),
            new SummaryTile(t.Get("summary.latency"), latency is null ? "—" : $"{SnapshotText.WholeMs(latency)} ms",
                HudPalette.Of(SnapshotText.LatencyTone(latency))),
            new SummaryTile(t.Get("summary.thoughts"), snapshot.Counters.ReasoningRounds.ToString("N0", t.Culture), HudPalette.Text),
        ];
    }

    /// <summary>切片格内的按键：每行一个，最多两行，多出的用 “…” 省略；没有按键时为 “—”。</summary>
    private static string SliceKeys(Translator translator, IReadOnlyList<string> keys)
    {
        if (keys.Count == 0)
        {
            return "—";
        }

        var labels = keys.Take(MaxKeysPerSlice).Select(key => SnapshotText.KeyLabel(translator, key)).ToArray();
        return string.Join("\n", labels) + (keys.Count > MaxKeysPerSlice ? "…" : string.Empty);
    }

    /// <summary>带正负号的整数，负号用 “−”。</summary>
    private static string Signed(int value) => value switch
    {
        > 0 => "+" + value,
        < 0 => "−" + -value,
        _ => "0",
    };

    /// <summary>把多行思考压成一段（较早的思考最多显示两行，不保留原有换行）。</summary>
    private static string SingleLine(string text) => string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
}
