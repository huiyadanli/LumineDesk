using LumineDesk.Core.Configuration;
using LumineDesk.Platform.Windows.Overlay;

namespace LumineDesk.App.Overlay;

/// <summary>
/// 计算遮罩左上角的屏幕坐标（物理像素）。
/// </summary>
public static class OverlayPlacement
{
    /// <summary>与客户区边缘的间距（物理像素）。</summary>
    public const int Margin = 16;

    /// <summary>按停靠位置计算遮罩的位置。窗口外右侧放不下时，退回客户区内右上角。</summary>
    /// <param name="dock">停靠位置。</param>
    /// <param name="client">游戏客户区。</param>
    /// <param name="width">遮罩宽度。</param>
    /// <param name="height">遮罩高度。</param>
    /// <param name="screen">虚拟桌面范围。</param>
    public static (int X, int Y) Compute(OverlayDock dock, ScreenRect client, int width, int height, ScreenRect screen)
    {
        if (dock == OverlayDock.OutsideRight)
        {
            if (client.Right + Margin + width <= screen.Right)
            {
                return (client.Right + Margin, client.Top);
            }

            dock = OverlayDock.TopRight;
        }

        var left = client.Left + Margin;
        var right = client.Right - Margin - width;
        var top = client.Top + Margin;
        var bottom = client.Bottom - Margin - height;
        return dock switch
        {
            OverlayDock.TopLeft => (left, top),
            OverlayDock.BottomLeft => (left, bottom),
            OverlayDock.BottomRight => (right, bottom),
            _ => (right, top),
        };
    }
}
