using LumineDesk.Core.Ports;

namespace LumineDesk.App.ViewModels;

/// <summary>窗口列表中的一项。</summary>
/// <param name="Info">窗口信息。</param>
public sealed record WindowItem(GameWindowInfo Info)
{
    /// <summary>窗口句柄。</summary>
    public nint Handle => Info.Handle;

    /// <summary>进程名与标题。</summary>
    public string Name => string.IsNullOrEmpty(Info.Title) ? Info.ProcessName : $"{Info.ProcessName} — {Info.Title}";

    /// <summary>客户区物理尺寸与缩放比例。</summary>
    public string Size => $"{Info.ClientWidth}×{Info.ClientHeight} · {Info.Dpi * 100 / 96}%" + (Info.DpiUnaware ? " · 不感知 DPI" : string.Empty);

    /// <summary>不可用的原因，可用时为 null。</summary>
    public string? Error => Info.Error;

    /// <summary>是否可以开始运行。</summary>
    public bool IsUsable => Info.Error is null;
}
