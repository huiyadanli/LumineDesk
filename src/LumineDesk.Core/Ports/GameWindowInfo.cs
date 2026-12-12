namespace LumineDesk.Core.Ports;

/// <summary>
/// 可选的顶层窗口。尺寸为客户区的物理像素。
/// </summary>
/// <param name="Handle">窗口句柄。</param>
/// <param name="Title">标题。</param>
/// <param name="ProcessName">进程的可执行文件名，如 YuanShen.exe。</param>
/// <param name="ClassName">窗口类名。</param>
/// <param name="ClientWidth">客户区宽度。</param>
/// <param name="ClientHeight">客户区高度。</param>
/// <param name="Dpi">窗口所在显示器的 DPI。</param>
/// <param name="DpiUnaware">窗口是否不感知 DPI（会被系统拉伸，相对移动可能失准）。</param>
/// <param name="Error">不能用于运行的原因（如客户区不是 1920×1080），可以运行时为 null。</param>
public sealed record GameWindowInfo(
    nint Handle,
    string Title,
    string ProcessName,
    string ClassName,
    int ClientWidth,
    int ClientHeight,
    int Dpi,
    bool DpiUnaware,
    string? Error);
