namespace LumineDesk.App.Views;

/// <summary>诊断窗口：运行记录、性能、日志三个页签，页面为单例，保留筛选和滚动位置。</summary>
public partial class DiagnosticsWindow
{
    /// <summary>创建诊断窗口。</summary>
    /// <param name="records">运行记录页。</param>
    /// <param name="performance">性能页。</param>
    /// <param name="log">日志页。</param>
    public DiagnosticsWindow(RecordsPage records, PerformancePage performance, LogPage log)
    {
        InitializeComponent();
        RecordsFrame.Content = records;
        PerformanceFrame.Content = performance;
        LogFrame.Content = log;
    }

    /// <summary>切到运行记录页（运行面板的“详情”）。</summary>
    public void ShowRecords() => Tabs.SelectedItem = RecordsTab;
}
