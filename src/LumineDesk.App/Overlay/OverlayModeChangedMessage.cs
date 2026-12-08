using LumineDesk.Core.Configuration;

namespace LumineDesk.App.Overlay;

/// <summary>Ctrl+F11 切换了遮罩档位，通知设置页刷新。</summary>
/// <param name="Mode">新的档位。</param>
public sealed record OverlayModeChangedMessage(OverlayMode Mode);
