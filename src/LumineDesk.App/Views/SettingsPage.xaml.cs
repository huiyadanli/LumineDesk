using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>设置页：模型服务、运行、遮罩和调试选项，修改后自动保存。</summary>
public partial class SettingsPage
{
    /// <summary>创建页面。</summary>
    /// <param name="viewModel">页面 ViewModel。</param>
    public SettingsPage(SettingsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
