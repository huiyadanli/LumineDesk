namespace LumineDesk.Platform.Windows.Overlay;

/// <summary>遮罩跟随的游戏窗口状态。</summary>
/// <param name="Client">客户区（物理像素）。</param>
/// <param name="Foreground">游戏是否在前台。</param>
public readonly record struct GameWindowAnchor(ScreenRect Client, bool Foreground);
