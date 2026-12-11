using System.Windows;
using LumineDesk.App.Services;
using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>设置窗口：语言、动鼠标时暂停、遮罩、API 密钥和数据文件夹；底部链接打开高级参数。</summary>
public partial class SettingsWindow
{
    /// <summary>辅助窗口。</summary>
    private readonly WindowManager _windows;

    /// <summary>创建设置窗口。</summary>
    public SettingsWindow(SettingsViewModel viewModel, WindowManager windows)
    {
        _windows = windows;
        DataContext = viewModel;
        InitializeComponent();
    }

    /// <summary>打开高级参数（以设置窗口为所有者）。</summary>
    private void OnOpenAdvanced(object sender, RoutedEventArgs e) => _windows.Show<AdvancedSettingsWindow>(this);
}
