using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LumineDesk.App.Localization;
using LumineDesk.App.Overlay;
using LumineDesk.App.Services;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 设置页：属性直接读写 <see cref="SettingsService.Current"/>，修改后防抖保存。正在运行的会话使用启动时的快照，不受影响。
/// 界面语言修改后立即生效。截图方式在 “开始” 页设置。
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IRecipient<OverlayModeChangedMessage>
{
    /// <summary>设置。</summary>
    private readonly SettingsService _settings;

    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>消息（调试选项变化时通知 “开始” 页）。</summary>
    private readonly IMessenger _messenger;

    /// <summary>模型服务工厂（检查服务）。</summary>
    private readonly IModelServerFactory _modelFactory;

    /// <summary>分辨率输入的错误。</summary>
    [ObservableProperty]
    private string? _frameSizeError;

    /// <summary>服务检查结果。</summary>
    [ObservableProperty]
    private string? _serverCheckResult;

    /// <summary>创建设置页。</summary>
    public SettingsViewModel(SettingsService settings, IModelServerFactory modelFactory, Translator translator,
        IMessenger messenger)
    {
        _settings = settings;
        _translator = translator;
        Languages = DisplayNames.Languages(translator);
        TakeoverModes = DisplayNames.TakeoverModes(translator);
        ContinuityModes = DisplayNames.ContinuityModes(translator);
        OverlayModes = DisplayNames.OverlayModes(translator);
        OverlayDocks = DisplayNames.OverlayDocks(translator);

        // 切换语言后，检查结果按新语言重新检查才有意义，先清空。
        translator.LanguageChanged += (_, _) => ServerCheckResult = null;
        _modelFactory = modelFactory;
        _messenger = messenger;
        messenger.Register(this);
        _frameSize = settings.Current.Capture.FrameSize;
    }

    /// <summary>界面语言选项（第一项为跟随系统）。</summary>
    public IReadOnlyList<Option<string>> Languages { get; }

    /// <summary>人手接管选项。</summary>
    public IReadOnlyList<Option<UserTakeoverMode>> TakeoverModes { get; }

    /// <summary>动作交接选项。</summary>
    public IReadOnlyList<Option<ContinuityMode>> ContinuityModes { get; }

    /// <summary>遮罩档位选项。</summary>
    public IReadOnlyList<Option<OverlayMode>> OverlayModes { get; }

    /// <summary>遮罩停靠选项。</summary>
    public IReadOnlyList<Option<OverlayDock>> OverlayDocks { get; }

    /// <summary>界面语言代码，空字符串表示跟随系统。修改后立即切换。</summary>
    public string Language
    {
        get => Current.Language ?? string.Empty;
        set
        {
            var code = string.IsNullOrEmpty(value) ? null : value;
            Set(Current.Language, code, v => Current.Language = v);
            _translator.SetLanguage(code);
        }
    }

    /// <summary>遮罩档位。</summary>
    public OverlayMode OverlayMode
    {
        get => Current.Overlay.Mode;
        set => Set(Current.Overlay.Mode, value, v => Current.Overlay.Mode = v);
    }

    /// <summary>遮罩停靠位置。</summary>
    public OverlayDock OverlayDock
    {
        get => Current.Overlay.Dock;
        set => Set(Current.Overlay.Dock, value, v => Current.Overlay.Dock = v);
    }

    /// <summary>遮罩背景不透明度（0.3~1）。</summary>
    public double OverlayOpacity
    {
        get => Current.Overlay.Opacity;
        set => Set(Current.Overlay.Opacity, Math.Clamp(value, 0.3, 1.0), v => Current.Overlay.Opacity = v);
    }

    /// <inheritdoc />
    public void Receive(OverlayModeChangedMessage message) => OnPropertyChanged(nameof(OverlayMode));

    /// <summary>当前设置。</summary>
    private AppSettings Current => _settings.Current;

    /// <summary>模型服务地址。</summary>
    public string ApiUrl
    {
        get => Current.ModelServer.ApiUrl;
        set => Set(Current.ModelServer.ApiUrl, value.Trim(), v => Current.ModelServer.ApiUrl = v);
    }

    /// <summary>模型名。</summary>
    public string ModelName
    {
        get => Current.ModelServer.ModelName;
        set => Set(Current.ModelServer.ModelName, value.Trim(), v => Current.ModelServer.ModelName = v);
    }

    /// <summary>API Key（DPAPI 加密保存）。</summary>
    public string ApiKey
    {
        get => Current.ModelServer.ApiKey ?? string.Empty;
        set => Set(Current.ModelServer.ApiKey ?? string.Empty, value,
            v => Current.ModelServer.ApiKey = string.IsNullOrEmpty(v) ? null : v);
    }

    /// <summary>最大生成 token 数。</summary>
    public int MaxTokens
    {
        get => Current.ModelServer.MaxTokens;
        set => Set(Current.ModelServer.MaxTokens, Math.Max(1, value), v => Current.ModelServer.MaxTokens = v);
    }

    /// <summary>请求超时（秒）。</summary>
    public double TimeoutSeconds
    {
        get => Current.ModelServer.TimeoutSeconds;
        set => Set(Current.ModelServer.TimeoutSeconds, Math.Max(1, value), v => Current.ModelServer.TimeoutSeconds = v);
    }

    /// <summary>模型输入的最大分辨率，如 1280x720。</summary>
    public string FrameSize
    {
        get => _frameSize;
        set
        {
            if (!SetProperty(ref _frameSize, value))
            {
                return;
            }

            try
            {
                Core.Configuration.FrameSize.Parse(value);
                FrameSizeError = null;
                Current.Capture.FrameSize = value.Trim();
                _settings.RequestSave();
            }
            catch (Exception exception)
            {
                FrameSizeError = exception.Message;
            }
        }
    }

    /// <summary>界面中的分辨率文本（可能无效）。</summary>
    private string _frameSize;

    /// <summary>人手接管方式。</summary>
    public UserTakeoverMode TakeoverMode
    {
        get => Current.UserTakeover.Mode;
        set => Set(Current.UserTakeover.Mode, value, v => Current.UserTakeover.Mode = v);
    }

    /// <summary>动作交接方式。</summary>
    public ContinuityMode ContinuityMode
    {
        get => Current.ActionContinuity.Mode;
        set => Set(Current.ActionContinuity.Mode, value, v => Current.ActionContinuity = Current.ActionContinuity with { Mode = v });
    }

    /// <summary>自适应交接的最大延长（毫秒，0~250）。</summary>
    public int MaxExtensionMs
    {
        get => Current.ActionContinuity.MaxExtensionMs;
        set => Set(Current.ActionContinuity.MaxExtensionMs, Math.Clamp(value, 0, ContinuitySettings.MaxExtensionLimitMs),
            v => Current.ActionContinuity = Current.ActionContinuity with { MaxExtensionMs = v });
    }

    /// <summary>自适应交接是否使用画面反馈。</summary>
    public bool VisualFeedback
    {
        get => Current.ActionContinuity.VisualFeedback;
        set => Set(Current.ActionContinuity.VisualFeedback, value,
            v => Current.ActionContinuity = Current.ActionContinuity with { VisualFeedback = v });
    }

    /// <summary>最大请求步数，0 表示不限。</summary>
    public int MaxSteps
    {
        get => Current.MaxSteps;
        set => Set(Current.MaxSteps, Math.Max(0, value), v => Current.MaxSteps = v);
    }

    /// <summary>JSONL 日志目录（相对路径以程序目录为根）。</summary>
    public string ExecutionDataDirectory
    {
        get => Current.ExecutionDataDirectory;
        set => Set(Current.ExecutionDataDirectory, value.Trim(), v => Current.ExecutionDataDirectory = v);
    }

    /// <summary>使用模拟模型服务（调试界面用）。</summary>
    public bool MockModelServer
    {
        get => Current.Debug.MockModelServer;
        set => SetDebug(Current.Debug.MockModelServer, value, v => Current.Debug.MockModelServer = v);
    }

    /// <summary>模拟服务以 reasoning 模式运行（否则为 instant 模式）。</summary>
    public bool MockReasoning
    {
        get => Current.Debug.MockReasoning;
        set => SetDebug(Current.Debug.MockReasoning, value, v => Current.Debug.MockReasoning = v);
    }

    /// <summary>使用模拟游戏环境（调试界面用）。</summary>
    public bool SimulateGame
    {
        get => Current.Debug.SimulateGame;
        set => SetDebug(Current.Debug.SimulateGame, value, v => Current.Debug.SimulateGame = v);
    }

    /// <summary>检查模型服务：读取 /health，显示模式和上下文参数。开启模拟服务时检查的是模拟服务。</summary>
    [RelayCommand]
    private async Task CheckServerAsync()
    {
        ServerCheckResult = _translator.Get("settings.server.checking");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1, TimeoutSeconds)));
            var debug = Current.Debug;
            using var connection = debug.MockModelServer
                ? _modelFactory.CreateMock(debug.MockReasoning)
                : _modelFactory.Create(_settings.Snapshot().ModelServer);
            var config = await connection.CheckServerConfigAsync(timeout.Token);
            ServerCheckResult = (debug.MockModelServer ? _translator.Get("settings.server.mockPrefix") : string.Empty) +
                                $"{DisplayNames.Of(_translator, config.Mode)} · max_len {config.MaxLen?.ToJsonString() ?? "?"} · " +
                                $"action_window_frames {config.ActionWindowFrames?.ToJsonString() ?? "?"}" +
                                (config.ReasoningHistoryRounds is { } rounds ? $" · reasoning_history_rounds {rounds}" : string.Empty) +
                                $" · force_thinking_steps {config.ForceThinkingSteps}";
        }
        catch (Exception exception)
        {
            ServerCheckResult = _translator.Format("settings.server.failed", exception.Message);
        }
    }

    /// <summary>写入调试选项，并通知运行页。</summary>
    private void SetDebug(bool oldValue, bool newValue, Action<bool> apply, [CallerMemberName] string? name = null)
    {
        if (oldValue == newValue)
        {
            return;
        }

        Set(oldValue, newValue, apply, name);
        _messenger.Send(new DebugSettingsChangedMessage(Current.Debug));
    }

    /// <summary>写入设置值并请求保存。</summary>
    private void Set<T>(T oldValue, T newValue, Action<T> apply, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(oldValue, newValue))
        {
            return;
        }

        apply(newValue);
        OnPropertyChanged(name);
        _settings.RequestSave();
    }
}
