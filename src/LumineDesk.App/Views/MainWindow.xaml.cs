using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls.Primitives;
using LumineDesk.App.Composition;
using LumineDesk.App.Localization;
using LumineDesk.App.Services;
using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>主窗口：三步（连接 → 窗口 → 开始），标题栏的 ⋯ 菜单打开其他窗口。</summary>
public partial class MainWindow
{
    /// <summary>主窗口 ViewModel。</summary>
    private readonly LauncherViewModel _viewModel;

    /// <summary>会话控制。</summary>
    private readonly SessionController _session;

    /// <summary>辅助窗口。</summary>
    private readonly WindowManager _windows;

    /// <summary>打开文件夹。</summary>
    private readonly FolderLauncher _folders;

    /// <summary>程序路径。</summary>
    private readonly AppPaths _paths;

    /// <summary>设置（执行记录目录）。</summary>
    private readonly SettingsService _settings;

    /// <summary>翻译（关于对话框）。</summary>
    private readonly Translator _translator;

    /// <summary>创建主窗口。</summary>
    public MainWindow(LauncherViewModel viewModel, SessionController session, WindowManager windows, FolderLauncher folders,
        AppPaths paths, SettingsService settings, Translator translator)
    {
        _viewModel = viewModel;
        _session = session;
        _windows = windows;
        _folders = folders;
        _paths = paths;
        _settings = settings;
        _translator = translator;
        DataContext = viewModel;
        InitializeComponent();
        viewModel.PropertyChanged += OnViewModelChanged;
    }

    /// <summary>步骤变化时把焦点放到下一步的主要控件上（第 2 步折叠后落在“开始”）。</summary>
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsActive)
        {
            return;
        }

        if (e.PropertyName == nameof(LauncherViewModel.IsWindowDone) && _viewModel.IsWindowDone && _viewModel.IsSetup)
        {
            Dispatcher.BeginInvoke(() => StartButton.Focus());
        }
    }

    /// <summary>在 ⋯ 按钮下方弹出菜单。</summary>
    private void OnOpenMenu(object sender, RoutedEventArgs e)
    {
        MoreMenu.PlacementTarget = MenuButton;
        MoreMenu.Placement = PlacementMode.Bottom;
        MoreMenu.IsOpen = true;
    }

    /// <summary>打开设置。</summary>
    private void OnOpenSettings(object sender, RoutedEventArgs e) => _windows.Show<SettingsWindow>(this);

    /// <summary>打开提示词。</summary>
    private void OnOpenPrompts(object sender, RoutedEventArgs e) => _windows.Show<PromptsWindow>(this);

    /// <summary>打开诊断（运行记录页）。</summary>
    private void OnOpenDiagnostics(object sender, RoutedEventArgs e) => _windows.Show<DiagnosticsWindow>(this).ShowRecords();

    /// <summary>打开执行记录文件夹。</summary>
    private void OnOpenDataFolder(object sender, RoutedEventArgs e) =>
        _folders.Open(_paths.Resolve(_settings.Current.ExecutionDataDirectory));

    /// <summary>关于：显示公开版本号，程序集元数据仍保留构建提交。</summary>
    private void OnAbout(object sender, RoutedEventArgs e)
    {
        var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "?";
        var publicVersion = version.Split('+', 2)[0];
        System.Windows.MessageBox.Show(this, _translator.Format("menu.aboutText", publicVersion), "LumineDesk", MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    /// <summary>关闭时先请求停止会话，并关闭全部辅助窗口；收尾在程序退出时等待。</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        _session.Stop();
        base.OnClosing(e);
        if (!e.Cancel)
        {
            _windows.CloseAll();
        }
    }
}
