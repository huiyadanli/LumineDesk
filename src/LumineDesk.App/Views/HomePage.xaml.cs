using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>“开始”页：运行状态、关键数字、三步准备和 AI 的思考。</summary>
public partial class HomePage
{
    /// <summary>创建“开始”页。</summary>
    /// <param name="viewModel">运行页 ViewModel。</param>
    public HomePage(RunViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
