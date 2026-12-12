using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>高级参数窗口：影响与原版一致性的参数和开发者选项，从设置窗口底部的链接打开。</summary>
public partial class AdvancedSettingsWindow
{
    /// <summary>创建高级参数窗口。</summary>
    public AdvancedSettingsWindow(AdvancedSettingsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
