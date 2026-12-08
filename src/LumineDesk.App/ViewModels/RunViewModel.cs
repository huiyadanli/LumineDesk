using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LumineDesk.App.Localization;
using LumineDesk.App.Services;
using LumineDesk.Core.Application;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// “开始”页：三步准备（游戏、窗口与截图方式、任务）、开始和停止。
/// 另以 10 Hz 拉取遥测快照，提供标题栏上的运行状态和运行时长。
/// </summary>
public sealed partial class RunViewModel : ObservableObject, IRecipient<GamesChangedMessage>,
    IRecipient<DebugSettingsChangedMessage>
{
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

    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>已显示的快照版本。</summary>
    private long _snapshotVersion = -1;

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

    /// <summary>运行状态（标题栏）。</summary>
    [ObservableProperty]
    private string _stateText = string.Empty;

    /// <summary>运行状态对应的颜色（运行绿色、暂停琥珀色、出错红色、其他灰色）。</summary>
    [ObservableProperty]
    private Brush _stateBrush = BrushOf(AgentState.Stopped);

    /// <summary>本次会话的运行时长（m:ss），还没有会话时为 “—”。</summary>
    [ObservableProperty]
    private string _elapsedText = "—";

    /// <summary>调试模式的提示（开启了模拟服务或模拟游戏环境时），未开启时为 null。</summary>
    [ObservableProperty]
    private string? _debugNotice;

    /// <summary>创建“开始”页。</summary>
    public RunViewModel(IWindowCatalog catalog, IPromptRepository prompts, SettingsService settings, SessionController session,
        TelemetryHub hub, IClock clock, Translator translator, IMessenger messenger)
    {
        _catalog = catalog;
        _prompts = prompts;
        _settings = settings;
        _session = session;
        _hub = hub;
        _clock = clock;
        _translator = translator;
        messenger.RegisterAll(this);
        translator.LanguageChanged += (_, _) => OnLanguageChanged();
        CaptureModes = DisplayNames.CaptureModes(translator);

        // 界面上已不提供 WGC HDR，旧设置中的 WGC HDR 改回 WGC。
        if (settings.Current.Capture.Mode == Core.Configuration.CaptureMode.WgcHdr)
        {
            settings.Current.Capture.Mode = Core.Configuration.CaptureMode.Wgc;
            settings.RequestSave();
        }

        StateText = translator.Get("state.Ready");
        LoadGames(settings.Current.SelectedGame);
        RefreshWindows();
        UpdateDebugNotice(settings.Current.Debug);
        _ = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Poll(),
            Dispatcher.CurrentDispatcher);
    }

    /// <summary>可选窗口。</summary>
    public ObservableCollection<WindowItem> Windows { get; } = [];

    /// <summary>游戏配置。</summary>
    public ObservableCollection<string> Games { get; } = [];

    /// <summary>截图方式选项。</summary>
    public IReadOnlyList<Option<CaptureMode>> CaptureModes { get; }

    /// <summary>截图方式（直接读写当前设置）。</summary>
    public CaptureMode CaptureMode
    {
        get => _settings.Current.Capture.Mode;
        set
        {
            if (_settings.Current.Capture.Mode == value)
            {
                return;
            }

            _settings.Current.Capture.Mode = value;
            OnPropertyChanged();
            _settings.RequestSave();
        }
    }

    /// <summary>所选窗口的检查结果：可用时显示尺寸，不可用时显示原因。</summary>
    public string? WindowHint => SelectedWindow switch
    {
        null when SimulateGame => _translator.Get("home.window.simulatedNone"),
        null => _translator.Get("home.window.none"),
        { IsUsable: true } window => _translator.Format("home.window.usable", window.Size),
        { } window when SimulateGame => _translator.Format("home.window.simulated", window.Size),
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
            Windows.Add(new WindowItem(info, _translator));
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
                ErrorMessage = info?.Error ?? _translator.Get("home.error.windowClosed");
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
            if (outcome.End == SessionEnd.Failed)
            {
                ErrorMessage = outcome.Error?.Message ?? _translator.Get("home.error.failed");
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

    /// <summary>切换语言：重新生成窗口列表、提示和状态文字。</summary>
    private void OnLanguageChanged()
    {
        RefreshWindows();
        OnPropertyChanged(nameof(WindowHint));
        UpdateDebugNotice(_settings.Current.Debug);
        _snapshotVersion = -1;
        Poll();
    }

    /// <summary>根据调试选项生成 “开始” 页顶部的提示。</summary>
    private void UpdateDebugNotice(DebugSettings debug)
    {
        var parts = new List<string>();
        if (debug.MockModelServer)
        {
            parts.Add(_translator.Format("home.debug.mockServer", DisplayNames.Of(_translator, debug.MockReasoning
                ? ModelMode.Reasoning
                : ModelMode.Instant)));
        }

        if (debug.SimulateGame)
        {
            parts.Add(_translator.Get("home.debug.simulateGame"));
        }

        DebugNotice = parts.Count == 0
            ? null
            : _translator.Format("home.debug.notice", string.Join(_translator.Get("common.listSeparator"), parts));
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

    /// <summary>拉取遥测快照，更新状态文字和运行时长。</summary>
    private void Poll()
    {
        var snapshot = _hub.Snapshot();
        if (snapshot.Version != _snapshotVersion)
        {
            _snapshotVersion = snapshot.Version;
            _snapshot = snapshot;
            var state = snapshot.Status.State;
            StateText = snapshot.Session is null && state == AgentState.Stopped
                ? _translator.Get("state.Ready")
                : DisplayNames.Of(_translator, state);
            StateBrush = BrushOf(state);
        }

        // 运行时长只在运行中走动，停止后保留最后的值。
        if (IsRunning && _snapshot?.SessionStartedUnix is { } started)
        {
            ElapsedText = SnapshotText.Duration(_clock.UnixNow - started);
        }
    }

    /// <summary>运行状态对应的画刷（冻结后缓存）。</summary>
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
