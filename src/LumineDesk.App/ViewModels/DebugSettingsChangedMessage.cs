using LumineDesk.Core.Configuration;

namespace LumineDesk.App.ViewModels;

/// <summary>高级参数修改了调试选项，通知主窗口刷新调试细条、窗口列表和开始按钮的可用状态。</summary>
/// <param name="Settings">当前的调试选项（界面线程上的实例，只读）。</param>
public sealed record DebugSettingsChangedMessage(DebugSettings Settings);
