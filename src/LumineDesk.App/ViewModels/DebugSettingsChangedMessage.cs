using LumineDesk.Core.Configuration;

namespace LumineDesk.App.ViewModels;

/// <summary>设置页修改了调试选项，通知运行页刷新提示和“开始”按钮的可用状态。</summary>
/// <param name="Settings">当前的调试选项（界面线程上的实例，只读）。</param>
public sealed record DebugSettingsChangedMessage(DebugSettings Settings);
