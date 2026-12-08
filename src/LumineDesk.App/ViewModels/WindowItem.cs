using LumineDesk.App.Localization;
using LumineDesk.Core.Ports;

namespace LumineDesk.App.ViewModels;

/// <summary>窗口列表中的一项。文字在创建时按当前语言生成，切换语言后由 “开始” 页重新创建。</summary>
public sealed class WindowItem
{
    /// <summary>创建一项。</summary>
    /// <param name="info">窗口信息。</param>
    /// <param name="translator">翻译。</param>
    public WindowItem(GameWindowInfo info, Translator translator)
    {
        Info = info;
        Size = $"{info.ClientWidth}×{info.ClientHeight} · {info.Dpi * 100 / 96}%" +
               (info.DpiUnaware ? " · " + translator.Get("home.window.dpiUnaware") : string.Empty);
    }

    /// <summary>窗口信息。</summary>
    public GameWindowInfo Info { get; }

    /// <summary>窗口句柄。</summary>
    public nint Handle => Info.Handle;

    /// <summary>进程名与标题。</summary>
    public string Name => string.IsNullOrEmpty(Info.Title) ? Info.ProcessName : $"{Info.ProcessName} — {Info.Title}";

    /// <summary>客户区物理尺寸与缩放比例。</summary>
    public string Size { get; }

    /// <summary>不可用的原因，可用时为 null。</summary>
    public string? Error => Info.Error;

    /// <summary>是否可以开始运行。</summary>
    public bool IsUsable => Info.Error is null;
}
