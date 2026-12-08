using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>性能统计页：关键指标、全链路各阶段耗时、暂停与动作交接统计。</summary>
public partial class PerformancePage
{
    /// <summary>创建页面。</summary>
    /// <param name="viewModel">页面 ViewModel。</param>
    public PerformancePage(PerformanceViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
