namespace LumineDesk.Core.Configuration;

/// <summary>
/// 截图方式。
/// </summary>
public enum CaptureMode
{
    /// <summary>Windows Graphics Capture（默认，自带鼠标指针）。</summary>
    Wgc,

    /// <summary>Windows Graphics Capture，HDR 画面转换为 SDR。</summary>
    WgcHdr,

    /// <summary>GDI BitBlt。</summary>
    BitBlt,

    /// <summary>DwmGetDxSharedSurface。</summary>
    DwmSharedSurface,
}
