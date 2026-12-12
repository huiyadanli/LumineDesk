using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LumineDesk.App.Localization;
using LumineDesk.App.Overlay;
using LumineDesk.App.Services;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 主窗口运行中的面板：状态、最新思考、延迟，以及遮罩档位、切回游戏和停止。信息主要看遮罩，这里只放最关键的内容。
/// </summary>
public sealed partial class RunPanelViewModel : ObservableObject, IRecipient<OverlayModeChangedMessage>
{
    /// <summary>会话控制。</summary>
    private readonly SessionController _session;

    /// <summary>设置（遮罩档位）。</summary>
    private readonly SettingsService _settings;

    /// <summary>桌面操作（切回游戏）。</summary>
    private readonly DesktopShell _shell;

    /// <summary>消息（遮罩档位变化）。</summary>
    private readonly IMessenger _messenger;

    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>状态短标签。</summary>
    [ObservableProperty]
    private string _stateLabel = string.Empty;

    /// <summary>状态色调。</summary>
    [ObservableProperty]
    private StatusTone _stateTone;

    /// <summary>服务端模式。</summary>
    [ObservableProperty]
    private string? _modeText;

    /// <summary>运行时长与步数。</summary>
    [ObservableProperty]
    private string _metaText = string.Empty;

    /// <summary>最新思考的标题（含几秒前），即时模式下为 null。</summary>
    [ObservableProperty]
    private string? _thoughtTitle;

    /// <summary>最新思考。</summary>
    [ObservableProperty]
    private string? _thoughtText;

    /// <summary>最近一步的端到端延迟（整数毫秒）。</summary>
    [ObservableProperty]
    private string _latencyText = "—";

    /// <summary>延迟色调。</summary>
    [ObservableProperty]
    private StatusTone _latencyTone;

    /// <summary>“推理 142 ms”。</summary>
    [ObservableProperty]
    private string _inferenceText = string.Empty;

    /// <summary>暂停、重试等说明，正常运行时为 null。</summary>
    [ObservableProperty]
    private string? _bannerText;

    /// <summary>失焦等待的倒计时（秒），不在失焦等待时为 null。</summary>
    [ObservableProperty]
    private int? _countdown;

    /// <summary>游戏不在前台时突出“切回游戏”。</summary>
    [ObservableProperty]
    private bool _isSwitchHighlighted;

    /// <summary>创建运行面板。</summary>
    public RunPanelViewModel(SessionController session, SettingsService settings, DesktopShell shell, IMessenger messenger,
        Translator translator)
    {
        _session = session;
        _settings = settings;
        _shell = shell;
        _messenger = messenger;
        _translator = translator;
        messenger.Register(this);
    }

    /// <summary>遮罩档位，与 Ctrl+F11 双向同步。</summary>
    public OverlayMode OverlayMode
    {
        get => _settings.Current.Overlay.Mode;
        set
        {
            if (_settings.Current.Overlay.Mode == value)
            {
                return;
            }

            _settings.Current.Overlay.Mode = value;
            _settings.RequestSave();
            OnPropertyChanged();
            _messenger.Send(new OverlayModeChangedMessage(value));
        }
    }

    /// <inheritdoc />
    public void Receive(OverlayModeChangedMessage message) => OnPropertyChanged(nameof(OverlayMode));

    /// <summary>用快照更新面板。</summary>
    /// <param name="snapshot">快照。</param>
    /// <param name="unixNow">当前 Unix 时间。</param>
    /// <param name="monotonicNow">当前单调时间。</param>
    public void Apply(TelemetrySnapshot snapshot, double unixNow, double monotonicNow)
    {
        var t = _translator;
        var state = snapshot.Status.State;
        StateLabel = DisplayNames.Of(t, state);
        StateTone = SnapshotText.Tone(state);
        ModeText = snapshot.Session is { } session ? DisplayNames.Of(t, session.Mode) : null;
        var elapsed = snapshot.SessionStartedUnix is { } started ? SnapshotText.Duration(unixNow - started) : "0:00";
        MetaText = t.Format("run.meta", elapsed, snapshot.Counters.Steps);
        if (snapshot.Thoughts.Count > 0)
        {
            var latest = snapshot.Thoughts[0];
            ThoughtTitle = t.Format("run.thoughtTitle", SnapshotText.Ago(t, unixNow - latest.ReceivedAtUnix));
            ThoughtText = latest.Text;
        }
        else
        {
            ThoughtTitle = snapshot.Session?.Mode == Core.Ports.ModelMode.Instant ? null : t.Get("run.thoughtWaiting");
            ThoughtText = null;
        }

        var endToEnd = snapshot.Metrics.GetValueOrDefault(TelemetryMetric.EndToEnd)?.Last;
        LatencyText = SnapshotText.WholeMs(endToEnd);
        LatencyTone = SnapshotText.LatencyTone(endToEnd);
        InferenceText = t.Format("overlay.inference", SnapshotText.WholeMs(snapshot.Metrics.GetValueOrDefault(TelemetryMetric.Inference)?.Last));
        BannerText = SnapshotText.Banner(t, snapshot, monotonicNow);
        Countdown = SnapshotText.FocusCountdown(snapshot, monotonicNow);
        IsSwitchHighlighted = state is AgentState.FocusLost or AgentState.Refocusing;
    }

    /// <summary>切回游戏窗口。</summary>
    [RelayCommand]
    private void SwitchToGame() => _shell.Activate(_session.OverlayTarget);

    /// <summary>停止运行。</summary>
    [RelayCommand]
    private void Stop() => _session.Stop();
}
