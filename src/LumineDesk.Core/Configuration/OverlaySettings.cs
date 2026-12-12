namespace LumineDesk.Core.Configuration;

/// <summary>
/// 遮罩窗口设置。
/// </summary>
public sealed class OverlaySettings
{
    /// <summary>显示档位。</summary>
    public OverlayMode Mode { get; set; } = OverlayMode.Compact;

    /// <summary>停靠位置。</summary>
    public OverlayDock Dock { get; set; } = OverlayDock.BottomLeft;

    /// <summary>背景不透明度（0.4~0.95，只作用于背景，不影响文字）。</summary>
    public double Opacity { get; set; } = 0.72;
}
