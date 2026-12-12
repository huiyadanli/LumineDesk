using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>提示词页：编辑游戏提示词并预览最终发送给模型的 system prompt。</summary>
public partial class PromptsPage
{
    /// <summary>创建页面。</summary>
    /// <param name="viewModel">页面 ViewModel。</param>
    public PromptsPage(PromptsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
