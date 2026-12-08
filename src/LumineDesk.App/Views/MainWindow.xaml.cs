using System.ComponentModel;
using System.Windows;
using LumineDesk.App.Composition;
using LumineDesk.App.Services;
using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>主窗口：左侧导航菜单，右侧显示所选页面。</summary>
public partial class MainWindow
{
    /// <summary>会话控制。</summary>
    private readonly SessionController _session;

    /// <summary>创建主窗口。</summary>
    /// <param name="viewModel">主窗口 ViewModel（标题栏上的运行状态）。</param>
    /// <param name="session">会话控制。</param>
    /// <param name="pages">页面提供者，导航时从容器中取出页面。</param>
    public MainWindow(MainWindowViewModel viewModel, SessionController session, ServiceProviderPageProvider pages)
    {
        _session = session;
        DataContext = viewModel;
        InitializeComponent();
        RootNavigation.SetPageProviderService(pages);
        Loaded += OnLoaded;
    }

    /// <summary>显示后默认打开“开始”页。</summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        RootNavigation.Navigate(typeof(HomePage));
    }

    /// <summary>关闭时先请求停止会话，收尾在程序退出时等待。</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        _session.Stop();
        base.OnClosing(e);
    }
}
