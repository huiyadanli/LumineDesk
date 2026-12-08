namespace LumineDesk.App.ViewModels;

/// <summary>主窗口：标题栏上常驻显示运行状态。各页面的 ViewModel 由页面自己持有。</summary>
/// <param name="run">运行状态来源（“开始”页）。</param>
public sealed class MainWindowViewModel(RunViewModel run)
{
    /// <summary>“开始”页，提供运行状态和运行时长。</summary>
    public RunViewModel Run { get; } = run;
}
