using System.Globalization;

namespace LumineDesk.Core.Configuration;

/// <summary>
/// 模型输入分辨率（原版 <c>frame_size.py</c> 与 <c>process_frame</c> 的尺寸计算）。
/// </summary>
/// <param name="MaxWidth">最大宽度。</param>
/// <param name="MaxHeight">最大高度。</param>
public readonly record struct FrameSize(int MaxWidth, int MaxHeight)
{
    /// <summary>宽度上限。</summary>
    public const int Max1080Width = 1920;

    /// <summary>高度上限。</summary>
    public const int Max1080Height = 1080;

    /// <summary>默认值 1280x720。</summary>
    public const string DefaultSpec = "1280x720";

    /// <summary>auto：上限 1920x1080。</summary>
    public static FrameSize Auto { get; } = new(Max1080Width, Max1080Height);

    /// <summary>
    /// 解析 "WxH"（如 1280x720）或 "auto"，宽高不小于 160x90，并限制在 1920x1080 以内。
    /// 空值返回 1280x720。
    /// </summary>
    /// <exception cref="ArgumentException">格式不合法或尺寸过小。</exception>
    public static FrameSize Parse(string? spec)
    {
        if (string.IsNullOrEmpty(spec))
        {
            return new FrameSize(1280, 720);
        }

        var raw = spec.Trim().ToLowerInvariant();
        if (raw == "auto")
        {
            return Auto;
        }

        var separator = raw.IndexOf('x');
        if (separator < 0)
        {
            throw new ArgumentException($"Invalid frame size '{spec}'; expected WxH (e.g. 1280x720) or 'auto'");
        }

        if (!int.TryParse(raw[..separator].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var width)
            || !int.TryParse(raw[(separator + 1)..].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var height))
        {
            throw new ArgumentException($"Invalid frame size '{spec}'; expected WxH (e.g. 1280x720) or 'auto'");
        }

        if (width < 160 || height < 90)
        {
            throw new ArgumentException($"Frame size {width}x{height} is too small (minimum 160x90)");
        }

        return new FrameSize(Math.Min(width, Max1080Width), Math.Min(height, Max1080Height));
    }

    /// <summary>
    /// 计算缩放后的尺寸：大于目标时按比例缩小，小于目标时不放大（原版 <c>process_frame</c>）。
    /// 取整使用银行家舍入，与 Python <c>round</c> 一致。
    /// </summary>
    public (int Width, int Height) ComputeTarget(int width, int height)
    {
        var scale = Math.Min(1.0, Math.Min((double)MaxWidth / Math.Max(width, 1), (double)MaxHeight / Math.Max(height, 1)));
        if (scale >= 1.0)
        {
            return (width, height);
        }

        var targetWidth = Math.Max(32, (int)Math.Round(width * scale, MidpointRounding.ToEven));
        var targetHeight = Math.Max(32, (int)Math.Round(height * scale, MidpointRounding.ToEven));
        return (targetWidth, targetHeight);
    }

    /// <summary>转为 "WxH" 文本。</summary>
    public override string ToString() => $"{MaxWidth}x{MaxHeight}";
}
