using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>运行记录页：每一步的状态、耗时、动作和思考，可筛选和搜索。</summary>
public partial class RecordsPage
{
    /// <summary>创建页面。</summary>
    /// <param name="viewModel">页面 ViewModel。</param>
    public RecordsPage(DetailsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
