using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Messaging;
using LumineDesk.App.Localization;
using LumineDesk.App.Services;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Telemetry;
using LumineDesk.Platform.Windows.Guard;
using LumineDesk.Platform.Windows.Overlay;
using Microsoft.Extensions.Logging;

namespace LumineDesk.App.Overlay;

/// <summary>
/// 遮罩的生命周期：游戏窗口（会话绑定的窗口，没有会话时为主窗口第 2 步选中的窗口）在前台、且有卡片要显示时显示并置顶，
/// 否则隐藏；每 100 ms 拉取一次快照并跟随游戏窗口。空闲时没有卡片，遮罩不出现。
/// 拖动或缩放游戏窗口时，由 <see cref="WindowMoveWatcher"/>（WinEventHook）的事件立即重新定位，不等下一次轮询。
/// Ctrl+F11 在隐藏、标准、详细之间切换。全部在界面线程上执行，热路径不感知遮罩。
/// </summary>
public sealed class OverlayController : IDisposable
{
    /// <summary>会话控制（当前游戏窗口）。</summary>
    private readonly SessionController _session;

    /// <summary>遥测汇总。</summary>
    private readonly TelemetryHub _hub;

    /// <summary>设置。</summary>
    private readonly SettingsService _settings;

    /// <summary>时钟。</summary>
    private readonly IClock _clock;

    /// <summary>消息。</summary>
    private readonly IMessenger _messenger;

    /// <summary>日志。</summary>
    private readonly ILogger<OverlayController> _logger;

    /// <summary>刷新计时器。</summary>
    private DispatcherTimer? _timer;

    /// <summary>档位切换热键。</summary>
    private KeyChordHotkey? _hotkey;

    /// <summary>遮罩窗口，第一次需要显示时创建。</summary>
    private OverlayWindow? _window;

    /// <summary>游戏窗口移动、缩放的监听，跟随目标窗口切换；遮罩关闭或没有目标时为 null。</summary>
    private WindowMoveWatcher? _watcher;

    /// <summary>上次设置的位置和置顶状态，相同时不重复调用 SetWindowPos。</summary>
    private (int X, int Y, bool Topmost)? _placed;

    /// <summary>创建控制器。</summary>
    public OverlayController(SessionController session, TelemetryHub hub, SettingsService settings, IClock clock,
        Translator translator, IMessenger messenger, ILogger<OverlayController> logger)
    {
        _session = session;
        _hub = hub;
        _settings = settings;
        _clock = clock;
        _messenger = messenger;
        _logger = logger;
        ViewModel = new OverlayViewModel(translator);
    }

    /// <summary>遮罩数据。</summary>
    public OverlayViewModel ViewModel { get; }

    /// <summary>开始刷新并监听 Ctrl+F11。必须在界面线程调用。</summary>
    public void Start()
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Tick(), dispatcher);
        _hotkey = new KeyChordHotkey(KeyChordHotkey.VirtualKeyControl, KeyChordHotkey.VirtualKeyF11, "lumine-overlay-hotkey",
            () => dispatcher.BeginInvoke(CycleMode));
    }

    /// <summary>切换到下一个档位并保存。</summary>
    public void CycleMode()
    {
        var overlay = _settings.Current.Overlay;
        overlay.Mode = overlay.Mode switch
        {
            OverlayMode.Hidden => OverlayMode.Compact,
            OverlayMode.Compact => OverlayMode.Detailed,
            _ => OverlayMode.Hidden,
        };
        _settings.RequestSave();
        _messenger.Send(new OverlayModeChangedMessage(overlay.Mode));
        Tick();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _timer?.Stop();
        _hotkey?.Dispose();
        Watch(0);
        _window?.Close();
    }

    /// <summary>一次刷新：决定是否显示，更新内容和位置。</summary>
    private void Tick()
    {
        var settings = _settings.Current.Overlay;
        var game = _session.OverlayTarget;
        Watch(settings.Mode == OverlayMode.Hidden ? 0 : game);
        var anchor = settings.Mode == OverlayMode.Hidden || game == 0 ? null : OverlayInterop.Query(game);
        if (anchor is not { Foreground: true } target)
        {
            Hide();
            return;
        }

        var outcome = _session.IsRunning ? null : _session.LastOutcome;
        ViewModel.Apply(_hub.Snapshot(), settings, _settings.Current.Debug, _clock.UnixNow, _clock.Now, outcome);
        if (!ViewModel.HasCard)
        {
            Hide();
            return;
        }

        var window = EnsureWindow();
        if (!window.IsVisible)
        {
            window.Show();
            _placed = null;
        }

        Follow(window, target);
    }

    /// <summary>
    /// 游戏窗口移动或缩放（WinEventHook，在界面线程上投递）：只重新定位，不更新内容。
    /// 窗口最小化或不在前台时立即隐藏；遮罩还没显示时什么也不做，交给下一次轮询。
    /// </summary>
    private void OnGameMoved(object? sender, EventArgs e)
    {
        if (_window is not { IsVisible: true } window || _watcher is null)
        {
            return;
        }

        if (OverlayInterop.Query(_watcher.Window) is not { Foreground: true } target)
        {
            Hide();
            return;
        }

        Follow(window, target);
    }

    /// <summary>按游戏客户区确定遮罩大小和位置，位置变化时才调用 SetWindowPos。</summary>
    private void Follow(OverlayWindow window, GameWindowAnchor target)
    {
        // 窗口大小固定：只按档位和游戏客户区高度确定，内容变化不改变大小，位置也就不会跳动。
        // 缩放游戏窗口会改变高度上限，立即完成布局，使下面读到的外框已是新大小。
        ViewModel.LimitHeight(target.Client.Height / VisualTreeHelper.GetDpi(window).DpiScaleY);
        window.UpdateLayout();
        if (OverlayInterop.GetBounds(window.Handle) is not { } bounds)
        {
            return;
        }

        var (x, y) = OverlayPlacement.Compute(_settings.Current.Overlay.Dock, target.Client, bounds.Width, bounds.Height,
            OverlayInterop.VirtualScreen());
        var placement = (x, y, true);
        if (_placed != placement)
        {
            OverlayInterop.Place(window.Handle, x, y, topmost: true);
            _placed = placement;
        }
    }

    /// <summary>
    /// 监听目标窗口的移动和缩放。目标变化时重新安装钩子（钩子按窗口所属进程订阅），为 0 时卸载。
    /// 钩子必须在界面线程上安装和卸载，这里只在 <see cref="Tick"/> 和 <see cref="Dispose"/> 中调用。
    /// </summary>
    private void Watch(nint game)
    {
        if (_watcher?.Window == game)
        {
            return;
        }

        if (_watcher is not null)
        {
            _watcher.Moved -= OnGameMoved;
            _watcher.Dispose();
            _watcher = null;
        }

        if (game == 0)
        {
            return;
        }

        _watcher = new WindowMoveWatcher(game);
        _watcher.Moved += OnGameMoved;
        if (!_watcher.IsActive)
        {
            _logger.LogDebug("Could not hook move events of window {Window}; the overlay follows it by polling only", game);
        }
    }

    /// <summary>隐藏遮罩。</summary>
    private void Hide()
    {
        if (_window is { IsVisible: true })
        {
            _window.Hide();
        }

        _placed = null;
    }

    /// <summary>创建遮罩窗口并设置样式。</summary>
    private OverlayWindow EnsureWindow()
    {
        if (_window is not null)
        {
            return _window;
        }

        _window = new OverlayWindow { DataContext = ViewModel };
        _window.EnsureHandle();
        if (!_window.CaptureExcluded)
        {
            _logger.LogWarning("Overlay could not be excluded from screen capture (requires Windows 10 2004 or later)");
        }

        return _window;
    }
}
