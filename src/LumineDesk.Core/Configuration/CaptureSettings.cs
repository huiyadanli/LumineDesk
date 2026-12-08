namespace LumineDesk.Core.Configuration;

/// <summary>
/// 截图设置。
/// </summary>
public sealed class CaptureSettings
{
    /// <summary>截图方式，默认 WGC。</summary>
    public CaptureMode Mode { get; set; } = CaptureMode.Wgc;

    /// <summary>模型输入最大分辨率 "WxH" 或 "auto"，默认 1280x720。</summary>
    public string FrameSize { get; set; } = Configuration.FrameSize.DefaultSpec;
}
