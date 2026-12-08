namespace LumineDesk.Core.Configuration;

/// <summary>遮罩相对游戏客户区的停靠位置。</summary>
public enum OverlayDock
{
    /// <summary>客户区内左上角。</summary>
    TopLeft,

    /// <summary>客户区内右上角。</summary>
    TopRight,

    /// <summary>客户区内左下角。</summary>
    BottomLeft,

    /// <summary>客户区内右下角。</summary>
    BottomRight,

    /// <summary>窗口外右侧；放不下时退回客户区内右上角。</summary>
    OutsideRight,
}
