using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LumineDesk.App.Services;
using LumineDesk.Core.Application;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// “开始”页：选择游戏和窗口、填写指令、开始和停止，并以 10 Hz 拉取遥测快照（状态、步数、耗时、思考）。
/// 日志和耗时表分别由 <see cref="LogViewModel"/>、<see cref="PerformanceViewModel"/> 提供。
/// </summary>
public sealed partial class RunViewModel : ObservableObject, IRecipient<GamesChangedMessage>,
    IRecipient<DebugSettingsChangedMessage>
{
    /// <summary>还没有运行过会话时的状态文字。</summary>
    private const string ReadyText = "准备就绪";

    /// <summary>空闲时的操作提示。</summary>
    private const string IdleHint = "选择游戏和窗口，写好任务后点击“开始”。运行中按 Ctrl+F12 随时停止。";

    /// <summary>状态颜色画刷的缓存（键为颜色文本）。</summary>
    private static readonly Dictionary<string, Brush> StateBrushes = [];

    /// <summary>窗口列表。</summary>
    private readonly IWindowCatalog _catalog;

    /// <summary>提示词（游戏列表）。</summary>
    private readonly IPromptRepository _prompts;

    /// <summary>设置。</summary>
    private readonly SettingsService _settings;

    /// <summary>会话控制。</summary>
    private readonly SessionController _session;

    /// <summary>遥测汇总。</summary>
    private readonly TelemetryHub _hub;

    /// <summary>时钟。</summary>
    private readonly IClock _clock;

    /// <summary>刷新计时器。</summary>
    private readonly DispatcherTimer _timer;

    /// <summary>已显示的快照版本。</summary>
    private long _snapshotVersion = -1;

    /// <summary>列表中最新的一条思考。</summary>
    private ThoughtEntry? _newestThought;

    /// <summary>最近一次快照。</summary>
    private TelemetrySnapshot? _snapshot;

    /// <summary>选中的窗口。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyPropertyChangedFor(nameof(WindowHint), nameof(IsWindowProblem))]
    private WindowItem? _selectedWindow;

    /// <summary>选中的游戏。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private string? _selectedGame;

    /// <summary>任务指令。</summary>
    [ObservableProperty]
    private string _instruction = string.Empty;

    /// <summary>是否正在运行。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    private bool _isRunning;

    /// <summary>启动前或运行结束时的错误。</summary>
    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>运行状态。</summary>
    [ObservableProperty]
    private string _stateText = ReadyText;

    /// <summary>运行状态对应的颜色（运行绿色、暂停琥珀色、出错红色、其他灰色）。</summary>
    [ObservableProperty]
    private Brush _stateBrush = BrushOf(AgentState.Stopped);

    /// <summary>状态附加说明（持续时长、倒计时、原因）；空闲时为操作提示。</summary>
    [ObservableProperty]
    private string? _stateDetail = IdleHint;

    /// <summary>本次会话的运行时长（m:ss），还没有会话时为 “—”。</summary>
    [ObservableProperty]
    private string _elapsedText = "—";

    /// <summary>已完成的步数。</summary>
    [ObservableProperty]
    private string _stepsText = "0";

    /// <summary>步数下方的说明（执行、思考、错误次数）。</summary>
    [ObservableProperty]
    private string _stepsDetail = "还没有开始";

    /// <summary>最近的端到端耗时（毫秒）。</summary>
    [ObservableProperty]
    private string _latencyText = "—";

    /// <summary>耗时下方的说明（中位数与实际观察频率）。</summary>
    [ObservableProperty]
    private string _latencyDetail = "截图到动作开始";

    /// <summary>上下文占用比例的文字（如 “42%”）。</summary>
    [ObservableProperty]
    private string _contextPercentText = "—";

    /// <summary>模式与服务地址。</summary>
    [ObservableProperty]
    private string? _sessionText;

    /// <summary>步数统计。</summary>
    [ObservableProperty]
    private string _countersText = "—";

    /// <summary>上下文占用。</summary>
    [ObservableProperty]
    private string _contextText = "—";

    /// <summary>上下文占用比例（0~100），未知时为 0。</summary>
    [ObservableProperty]
    private double _contextPercent;

    /// <summary>正在执行的动作。</summary>
    [ObservableProperty]
    private string? _currentAction;

    /// <summary>最近一次错误。</summary>
    [ObservableProperty]
    private string? _lastError;

    /// <summary>JSONL 日志路径。</summary>
    [ObservableProperty]
    private string? _logPath;

    /// <summary>调试模式的提示（开启了模拟服务或模拟游戏环境时），未开启时为 null。</summary>
    [ObservableProperty]
    private string? _debugNotice;

    /// <summary>创建“开始”页。</summary>
    public RunViewModel(IWindowCatalog catalog, IPromptRepository prompts, SettingsService settings, SessionController session,
        TelemetryHub hub, IClock clock, IMessenger messenger)
    {
        _catalog = catalog;
        _prompts = prompts;
        _settings = settings;
        _session = session;
        _hub = hub;
        _clock = clock;
        messenger.RegisterAll(this);

        LoadGames(settings.Current.SelectedGame);
        RefreshWindows();
        UpdateDebugNotice(settings.Current.Debug);
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Poll(),
            Dispatcher.CurrentDispatcher);
    }

    /// <summary>可选窗口。</summary>
    public ObservableCollection<WindowItem> Windows { get; } = [];

    /// <summary>游戏配置。</summary>
    public ObservableCollection<string> Games { get; } = [];

    /// <summary>最近的思考，最新的在前。</summary>
    public ObservableCollection<ThoughtItem> Thoughts { get; } = [];

    /// <summary>所选窗口的检查结果：可用时显示尺寸，不可用时显示原因。</summary>
    public string? WindowHint => SelectedWindow switch
    {
        null when SimulateGame => "模拟游戏环境：可以不选窗口",
        null => "没有选择窗口。请先打开游戏，再点击右侧的刷新按钮",
        { IsUsable: true } window => $"可以使用 · {window.Size}",
        { } window when SimulateGame => $"模拟游戏环境：只用于显示遮罩 · {window.Size}",
        { } window => window.Error,
    };

    /// <summary>所选窗口是否不能用于运行（用于把提示显示为红色）。</summary>
    public bool IsWindowProblem => !SimulateGame && SelectedWindow is not { IsUsable: true };

    /// <inheritdoc />
    public void Receive(GamesChangedMessage message) => LoadGames(message.SelectGame ?? SelectedGame);

    /// <inheritdoc />
    public void Receive(DebugSettingsChangedMessage message)
    {
        UpdateDebugNotice(message.Settings);
        StartCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(WindowHint));
        OnPropertyChanged(nameof(IsWindowProblem));
    }

    /// <summary>是否使用模拟游戏环境：此时任意窗口（或不选窗口）都可以开始。</summary>
    private bool SimulateGame => _settings.Current.Debug.SimulateGame;

    /// <summary>重新枚举窗口，并尽量保留当前选择（否则按上次的窗口或游戏的进程名选择）。</summary>
    [RelayCommand]
    private void RefreshWindows()
    {
        var previous = SelectedWindow?.Handle;
        Windows.Clear();
        foreach (var info in _catalog.List().OrderBy(info => info.Error is null ? 0 : 1).ThenBy(info => info.ProcessName))
        {
            Windows.Add(new WindowItem(info));
        }

        SelectedWindow = Windows.FirstOrDefault(item => item.Handle == previous) ?? FindPreferredWindow();
    }

    /// <summary>开始运行，直到会话结束。</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        if (SelectedGame is not { } game)
        {
            return;
        }

        // 1. 确定窗口。
        var settings = _settings.Current;
        nint handle;
        if (SimulateGame)
        {
            // 模拟游戏环境：窗口只用于遮罩定位，不校验，也不记作上次的游戏窗口。
            handle = SelectedWindow is { } selected && _catalog.Describe(selected.Handle) is not null ? selected.Handle : 0;
        }
        else
        {
            if (SelectedWindow is not { } window)
            {
                return;
            }

            // 重新读取窗口状态：列表可能已经过时（窗口关闭或改变大小）。
            var info = _catalog.Describe(window.Handle);
            if (info?.Error is not null || info is null)
            {
                ErrorMessage = info?.Error ?? "所选窗口已关闭";
                RefreshWindows();
                return;
            }

            // 记住窗口。
            settings.LastWindow = new WindowMatch { ProcessName = info.ProcessName, ClassName = info.ClassName };
            handle = window.Handle;
        }

        // 2. 记住指令。
        var instruction = Instruction.Trim();
        if (instruction.Length > 0)
        {
            if (!settings.Games.TryGetValue(game, out var profile))
            {
                profile = new GameProfileSettings();
                settings.Games[game] = profile;
            }

            profile.Instruction = instruction;
        }

        _settings.RequestSave();

        // 3. 运行。
        ErrorMessage = null;
        IsRunning = true;
        try
        {
            var outcome = await _session.RunAsync(game, instruction.Length > 0 ? instruction : null, handle);
            LogPath = outcome.LogPath;
            if (outcome.End == SessionEnd.Failed)
            {
                ErrorMessage = outcome.Error?.Message ?? "运行出错";
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsRunning = false;
            Poll();
        }
    }

    /// <summary>是否可以开始。</summary>
    private bool CanStart() =>
        !IsRunning && SelectedGame is not null && (SimulateGame || SelectedWindow is { IsUsable: true });

    /// <summary>停止运行。</summary>
    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Stop() => _session.Stop();

    /// <summary>选中的窗口变化时告诉会话控制，没有会话运行时遮罩跟随这个窗口。</summary>
    partial void OnSelectedWindowChanged(WindowItem? value) => _session.SelectedWindow = value?.Handle ?? 0;

    /// <summary>切换游戏：带出该游戏的指令，并按进程名选择窗口。</summary>
    partial void OnSelectedGameChanged(string? value)
    {
        if (value is null)
        {
            return;
        }

        var settings = _settings.Current;
        Instruction = settings.Games.TryGetValue(value, out var profile) && profile.Instruction is { } text
            ? text
            : settings.DefaultInstruction;
        if (settings.SelectedGame != value)
        {
            settings.SelectedGame = value;
            _settings.RequestSave();
        }

        if (SelectedWindow is not { IsUsable: true } && FindPreferredWindow() is { } preferred)
        {
            SelectedWindow = preferred;
        }
    }

    /// <summary>根据调试选项生成运行页顶部的提示。</summary>
    private void UpdateDebugNotice(DebugSettings debug)
    {
        var parts = new List<string>();
        if (debug.MockModelServer)
        {
            parts.Add($"模拟模型服务（{(debug.MockReasoning ? "reasoning" : "instant")}）");
        }

        if (debug.SimulateGame)
        {
            parts.Add("模拟游戏环境（不检查窗口，不发送键鼠输入）");
        }

        DebugNotice = parts.Count == 0 ? null : string.Join("；", parts) + "。可在设置页关闭。";
    }

    /// <summary>重新载入游戏列表。</summary>
    private void LoadGames(string? select)
    {
        Games.Clear();
        foreach (var game in _prompts.ListGames())
        {
            Games.Add(game);
        }

        SelectedGame = select is not null && Games.Contains(select) ? select : Games.FirstOrDefault();
    }

    /// <summary>按上次的窗口或当前游戏的进程名找到窗口，优先可用的。</summary>
    private WindowItem? FindPreferredWindow()
    {
        var settings = _settings.Current;
        var process = SelectedGame is not null && settings.Games.TryGetValue(SelectedGame, out var profile)
            ? profile.ProcessName
            : null;
        bool Matches(WindowItem item, string? name) =>
            !string.IsNullOrEmpty(name) && string.Equals(item.Info.ProcessName, name, StringComparison.OrdinalIgnoreCase);

        return Windows.Where(item => Matches(item, process) || Matches(item, settings.LastWindow?.ProcessName))
            .OrderBy(item => item.IsUsable ? 0 : 1)
            .ThenBy(item => Matches(item, process) ? 0 : 1)
            .FirstOrDefault();
    }

    /// <summary>拉取遥测快照。</summary>
    private void Poll()
    {
        var snapshot = _hub.Snapshot();
        if (snapshot.Version != _snapshotVersion)
        {
            _snapshotVersion = snapshot.Version;
            _snapshot = snapshot;
            Apply(snapshot);
        }

        UpdateStateDetail();
    }

    /// <summary>把快照映射到界面属性。</summary>
    private void Apply(TelemetrySnapshot snapshot)
    {
        var state = snapshot.Status.State;
        StateText = snapshot.Session is null && state == AgentState.Stopped ? ReadyText : DisplayNames.Of(state);
        StateBrush = BrushOf(state);
        if (snapshot.Session is { } session)
        {
            SessionText = $"{session.Game} · {DisplayNames.Of(session.Mode)} · {session.ApiUrl}";
            LogPath = session.LogPath;
        }

        var counters = snapshot.Counters;
        CountersText = SnapshotText.Counters(counters);
        StepsText = counters.Steps.ToString("N0");
        StepsDetail = snapshot.Session is null
            ? "还没有开始"
            : $"执行 {counters.Executed} · 思考 {counters.ReasoningRounds} · 错误 {counters.InferenceErrors}";

        var endToEnd = snapshot.Metrics.GetValueOrDefault(TelemetryMetric.EndToEnd);
        LatencyText = endToEnd is null ? "—" : $"{SnapshotText.Ms(endToEnd.Last)} ms";
        LatencyDetail = endToEnd is null
            ? "截图到动作开始"
            : $"中位数 {SnapshotText.Ms(endToEnd.P50)} ms" +
              (snapshot.ObservationRateHz is { } rate ? $" · {rate:F1} 次/秒" : string.Empty);

        var context = snapshot.Context;
        ContextText = SnapshotText.Context(context);
        ContextPercent = Math.Clamp((context.Fill ?? 0) * 100, 0, 100);
        ContextPercentText = context.Fill is null ? "—" : $"{ContextPercent:F0}%";

        CurrentAction = snapshot.CurrentAction is { } action ? $"#{snapshot.CurrentActionIndex} {action}" : null;
        LastError = snapshot.LastError;

        // 思考没有变化时不重建列表（保留滚动位置）。
        var newest = snapshot.Thoughts.Count > 0 ? snapshot.Thoughts[0] : null;
        if (newest == _newestThought && snapshot.Thoughts.Count == Thoughts.Count)
        {
            return;
        }

        _newestThought = newest;
        Thoughts.Clear();
        foreach (var thought in snapshot.Thoughts)
        {
            var time = DateTimeOffset.FromUnixTimeMilliseconds((long)(thought.ReceivedAtUnix * 1000)).LocalDateTime;
            Thoughts.Add(new ThoughtItem($"#{thought.ObservationIndex} · {time:HH:mm:ss}", thought.Text));
        }
    }

    /// <summary>状态的持续时长、倒计时和运行时长，每次轮询都更新。</summary>
    private void UpdateStateDetail()
    {
        if (_snapshot is not { } snapshot)
        {
            return;
        }

        var detail = SnapshotText.StateDetail(snapshot, _clock.UnixNow, _clock.Now);
        StateDetail = detail ?? (IsRunning ? null : IdleHint);

        // 运行时长只在运行中走动，停止后保留最后的值。
        if (IsRunning && snapshot.SessionStartedUnix is { } started)
        {
            ElapsedText = SnapshotText.Duration(_clock.UnixNow - started);
        }
    }

    /// <summary>运行状态对应的画刷（冻结后缓存，所有界面线程共用）。</summary>
    private static Brush BrushOf(AgentState state)
    {
        var color = SnapshotText.StateColor(state);
        if (!StateBrushes.TryGetValue(color, out var brush))
        {
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            StateBrushes[color] = brush;
        }

        return brush;
    }
}
