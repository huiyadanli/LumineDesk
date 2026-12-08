using LumineDesk.App.Overlay;
using LumineDesk.Core.Configuration;
using LumineDesk.Platform.Windows.Overlay;

namespace LumineDesk.App.Tests;

/// <summary>遮罩定位。</summary>
public class OverlayPlacementTests
{
    /// <summary>游戏客户区：1920×1080，位于 (100, 50)。</summary>
    private static readonly ScreenRect Client = new(100, 50, 1920, 1080);

    /// <summary>四个角在客户区内留出边距。</summary>
    [Theory]
    [InlineData(OverlayDock.TopLeft, 116, 66)]
    [InlineData(OverlayDock.TopRight, 1704, 66)]
    [InlineData(OverlayDock.BottomLeft, 116, 914)]
    [InlineData(OverlayDock.BottomRight, 1704, 914)]
    public void CornersStayInsideClient(OverlayDock dock, int x, int y)
    {
        Assert.Equal((x, y), OverlayPlacement.Compute(dock, Client, 300, 200, new ScreenRect(0, 0, 3840, 2160)));
    }

    /// <summary>窗口外右侧放得下时贴在右侧，放不下时退回右上角。</summary>
    [Fact]
    public void OutsideRightFallsBackWhenOffScreen()
    {
        Assert.Equal((2036, 50), OverlayPlacement.Compute(OverlayDock.OutsideRight, Client, 300, 200, new ScreenRect(0, 0, 3840, 2160)));
        Assert.Equal((1704, 66), OverlayPlacement.Compute(OverlayDock.OutsideRight, Client, 300, 200, new ScreenRect(0, 0, 2200, 1200)));
    }
}
