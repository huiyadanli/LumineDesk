namespace LumineDesk.Core.Ports;

/// <summary>
/// 编码后的模型输入帧。
/// </summary>
/// <param name="Jpeg">JPEG 字节。</param>
/// <param name="Width">缩放后的宽度。</param>
/// <param name="Height">缩放后的高度。</param>
/// <param name="ResizeMs">缩放耗时（毫秒）。</param>
/// <param name="EncodeMs">JPEG 编码耗时（毫秒）。</param>
public sealed record EncodedFrame(byte[] Jpeg, int Width, int Height, double ResizeMs, double EncodeMs);
