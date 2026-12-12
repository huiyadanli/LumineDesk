using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LumineDesk.App.Localization;
using LumineDesk.App.Services;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Infrastructure.ModelServer;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 主窗口第 1 步：连接模型服务。连接即 <c>GET /health</c>（字段校验与原版相同）并计时，
/// 不调用 /reset、不发推理请求。地址、密钥或模拟服务变化后作废旧结果。
/// </summary>
public sealed partial class ConnectStepViewModel : ObservableObject, IRecipient<ConnectionSettingsChangedMessage>,
    IRecipient<DebugSettingsChangedMessage>
{
    /// <summary>设置。</summary>
    private readonly SettingsService _settings;

    /// <summary>模型服务工厂。</summary>
    private readonly IModelServerFactory _modelFactory;

    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>进行中的检查的取消源；修改连接设置时取消。</summary>
    private CancellationTokenSource? _cancellation;

    /// <summary>连接设置的版本，防止旧请求覆盖新地址的结果。</summary>
    private long _revision;

    /// <summary>最近一次检查时的模拟服务开关，只在它们变化时作废结果。</summary>
    private (bool Mock, bool Reasoning) _checkedDebug;

    /// <summary>最近一次成功检查得到的服务端配置。</summary>
    private ServerConfig? _config;

    /// <summary>最近一次成功检查的往返耗时（毫秒）。</summary>
    private double _roundTripMs;

    /// <summary>检查状态。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnected), nameof(IsChecking), nameof(IsFailed), nameof(ButtonText), nameof(SummaryText),
        nameof(StatusText))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    private ServerConnectionState _state;

    /// <summary>失败说明，未失败时为 null。</summary>
    [ObservableProperty]
    private FailureInfo? _failure;

    /// <summary>是否展开了 API 密钥输入框。</summary>
    [ObservableProperty]
    private bool _isApiKeyEditorOpen;

    /// <summary>创建第 1 步。</summary>
    public ConnectStepViewModel(SettingsService settings, IModelServerFactory modelFactory, Translator translator, IMessenger messenger)
    {
        _settings = settings;
        _modelFactory = modelFactory;
        _translator = translator;
        messenger.RegisterAll(this);
        translator.LanguageChanged += (_, _) => OnLanguageChanged();
    }

    /// <summary>连接成功或失败（状态离开“检查中”）时触发，主窗口据此展开下一步。</summary>
    public event EventHandler? Completed;

    /// <summary>当前设置。</summary>
    private AppSettings Current => _settings.Current;

    /// <summary>是否使用模拟模型服务。</summary>
    public bool IsMock => Current.Debug.MockModelServer;

    /// <summary>服务地址（直接读写设置）。</summary>
    public string ApiUrl
    {
        get => Current.ModelServer.ApiUrl;
        set
        {
            var text = value.Trim();
            if (text == Current.ModelServer.ApiUrl)
            {
                return;
            }

            Current.ModelServer.ApiUrl = text;
            _settings.RequestSave();
            OnPropertyChanged();
            Invalidate();
        }
    }

    /// <summary>API 密钥（DPAPI 加密保存），设置窗口与主窗口共用。</summary>
    public string ApiKey
    {
        get => Current.ModelServer.ApiKey ?? string.Empty;
        set
        {
            var key = string.IsNullOrEmpty(value) ? null : value;
            if (key == Current.ModelServer.ApiKey)
            {
                return;
            }

            Current.ModelServer.ApiKey = key;
            _settings.RequestSave();
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasApiKey));
            OnPropertyChanged(nameof(ApiKeyLinkText));
            Invalidate();
        }
    }

    /// <summary>是否已设置密钥。</summary>
    public bool HasApiKey => !string.IsNullOrEmpty(Current.ModelServer.ApiKey);

    /// <summary>密钥链接的文字：“需要 API 密钥？”或“已设置密钥 · 更改”。</summary>
    public string ApiKeyLinkText => _translator.Get(HasApiKey ? "connect.apiKeySet" : "connect.apiKeyNeeded");

    /// <summary>地址格式是否有效；模拟服务不需要地址。</summary>
    public bool HasValidAddress
    {
        get
        {
            if (IsMock)
            {
                return true;
            }

            try
            {
                ModelEndpoint.Normalize(ApiUrl);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }

    /// <summary>是否已连接成功。</summary>
    public bool IsConnected => State == ServerConnectionState.Connected;

    /// <summary>是否正在连接。</summary>
    public bool IsChecking => State == ServerConnectionState.Checking;

    /// <summary>是否连接失败。</summary>
    public bool IsFailed => State == ServerConnectionState.Failed;

    /// <summary>按钮文字：连接 / 正在连接 / 重试。</summary>
    public string ButtonText => _translator.Get(State switch
    {
        ServerConnectionState.Checking => "connect.checking",
        ServerConnectionState.Failed => "connect.retry",
        _ => "connect.button",
    });

    /// <summary>输入框下方的状态行：检查中、地址无效时的提示；成功和失败另有展示。</summary>
    public string? StatusText => State switch
    {
        ServerConnectionState.Checking => _translator.Get("connect.checkingHint"),
        ServerConnectionState.Idle when !HasValidAddress => _translator.Get("connect.invalid"),
        _ => null,
    };

    /// <summary>已连接时的摘要：地址 · 模式 · 上下文 · 往返耗时。</summary>
    public string? SummaryText
    {
        get
        {
            if (!IsConnected || _config is not { } config)
            {
                return null;
            }

            var parts = new List<string> { DisplayAddress, DisplayNames.Of(_translator, config.Mode) };
            if (config.MaxLen is System.Text.Json.Nodes.JsonValue maxLen && maxLen.TryGetValue<int>(out var tokens) && tokens > 0)
            {
                parts.Add(_translator.Format("connect.context", SnapshotText.Tokens(tokens)));
            }

            parts.Add($"{Math.Round(_roundTripMs):F0} ms");
            return string.Join(" · ", parts);
        }
    }

    /// <summary>摘要中的地址：去掉协议前缀；模拟服务显示为“模拟服务”。</summary>
    private string DisplayAddress
    {
        get
        {
            if (IsMock)
            {
                return _translator.Get("connect.mock");
            }

            return Uri.TryCreate(ApiUrl, UriKind.Absolute, out var uri) ? uri.Authority + uri.AbsolutePath.TrimEnd('/') : ApiUrl;
        }
    }

    /// <summary>启动时自动连接一次：地址非空且有效时才连接。</summary>
    public Task AutoConnectAsync() =>
        HasValidAddress && (IsMock || !string.IsNullOrWhiteSpace(ApiUrl)) && !IsChecking
            ? ConnectAsync()
            : Task.CompletedTask;

    /// <inheritdoc />
    public void Receive(ConnectionSettingsChangedMessage message)
    {
        OnPropertyChanged(nameof(ApiKey));
        OnPropertyChanged(nameof(HasApiKey));
        OnPropertyChanged(nameof(ApiKeyLinkText));
        Invalidate();
    }

    /// <inheritdoc />
    public void Receive(DebugSettingsChangedMessage message)
    {
        if ((message.Settings.MockModelServer, message.Settings.MockReasoning) == _checkedDebug && State != ServerConnectionState.Checking)
        {
            return;
        }

        OnPropertyChanged(nameof(IsMock));
        Invalidate();

        // 模拟服务在本进程内，切换后直接重新连接。
        if (message.Settings.MockModelServer)
        {
            _ = AutoConnectAsync();
        }
    }

    /// <summary>读取 /health 并计时。开启模拟服务时检查的是模拟服务。</summary>
    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        var revision = ++_revision;
        _cancellation?.Cancel();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1, Current.ModelServer.TimeoutSeconds)));
        _cancellation = timeout;
        var debug = Current.Debug;
        _checkedDebug = (debug.MockModelServer, debug.MockReasoning);
        Failure = null;
        State = ServerConnectionState.Checking;
        try
        {
            using var connection = debug.MockModelServer
                ? _modelFactory.CreateMock(debug.MockReasoning)
                : _modelFactory.Create(_settings.Snapshot().ModelServer);
            var watch = Stopwatch.StartNew();
            var config = await connection.CheckServerConfigAsync(timeout.Token);
            if (revision != _revision)
            {
                return;
            }

            _roundTripMs = watch.Elapsed.TotalMilliseconds;
            _config = config;
            State = ServerConnectionState.Connected;
        }
        catch (Exception exception)
        {
            if (revision != _revision)
            {
                return;
            }

            _config = null;
            Failure = FailureInfo.FromException(_translator, exception);
            State = ServerConnectionState.Failed;
        }
        finally
        {
            if (ReferenceEquals(_cancellation, timeout))
            {
                _cancellation = null;
            }
        }

        Completed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>地址有效且没有进行中的检查时才能连接。</summary>
    private bool CanConnect() => HasValidAddress && !IsChecking;

    /// <summary>展开 API 密钥输入框。</summary>
    [RelayCommand]
    private void OpenApiKeyEditor() => IsApiKeyEditorOpen = true;

    /// <summary>作废旧结果：取消进行中的检查，回到未连接。</summary>
    public void Invalidate()
    {
        _revision++;
        _cancellation?.Cancel();
        _config = null;
        Failure = null;
        State = ServerConnectionState.Idle;
        OnPropertyChanged(nameof(HasValidAddress));
        OnPropertyChanged(nameof(StatusText));
        ConnectCommand.NotifyCanExecuteChanged();
    }

    /// <summary>切换语言后重新生成文字；失败说明按新语言重新取文案。</summary>
    private void OnLanguageChanged()
    {
        if (Failure is { } failure)
        {
            Failure = FailureInfo.Describe(_translator, failure.Kind, failure.Details);
        }

        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(ApiKeyLinkText));
    }
}
