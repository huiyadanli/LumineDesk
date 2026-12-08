using System.Diagnostics;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Capture;
using OpenCvSharp;

namespace LumineDesk.Platform.Windows.Tests.Imaging;

/// <summary>
/// 对照实现：模型输入的预处理（原版 <c>process_frame</c>）与交接用的画面签名（原版 <c>continuity_observation</c>），
/// 直接调用与 cv2 相同的 OpenCV。程序原先用它，现在换成了纯 C# 的 <c>FrameEncoder</c>；
/// 这里保留它，在测试中逐字节对照，基准工具也链接这个文件比较耗时。
/// <para>
/// 原版先把整帧 BGRA 转为 BGR 再缩放；这里直接缩放 BGRA 原帧（双线性和区域插值按通道独立计算，结果相同），
/// 只对缩放后的小图做一次颜色转换。中间图像复用，不为每帧分配。
/// </para>
/// </summary>
public sealed class OpenCvFrameEncoder : IFrameEncoder, IDisposable
{
    /// <summary>签名的宽度。</summary>
    public const int SignatureWidth = 20;

    /// <summary>签名的高度。</summary>
    public const int SignatureHeight = 12;

    /// <summary>保护预处理用的中间图像。</summary>
    private readonly object _encodeLock = new();

    /// <summary>保护签名用的中间图像。</summary>
    private readonly object _signatureLock = new();

    /// <summary>缩放后的 BGRA。</summary>
    private readonly Mat _resized = new();

    /// <summary>转换后的 BGR。</summary>
    private readonly Mat _bgr = new();

    /// <summary>签名缩略图（BGRA）。</summary>
    private readonly Mat _thumbnail = new();

    /// <inheritdoc />
    /// <exception cref="ArgumentException">帧不是本平台的截图帧。</exception>
    public EncodedFrame Encode(IFrameLease frame, FrameSize target)
    {
        var pixels = AsPixels(frame);
        lock (_encodeLock)
        {
            using var source = Wrap(pixels);
            var (width, height) = target.ComputeTarget(pixels.Width, pixels.Height);

            // 1. 缩小到目标尺寸（不放大），再转为 BGR。
            var started = Stopwatch.GetTimestamp();
            Preprocess(source, width, height);
            var resizeMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

            // 2. JPEG 编码，参数与 cv2.imencode(".jpg") 的默认值相同（质量 95）。
            started = Stopwatch.GetTimestamp();
            if (!Cv2.ImEncode(".jpg", _bgr, out var jpeg))
            {
                throw new InvalidOperationException("Failed to JPEG-encode captured frame");
            }

            var encodeMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            return new EncodedFrame(jpeg, width, height, resizeMs, encodeMs);
        }
    }

    /// <summary>
    /// 画面签名：区域插值缩到 20×12，每个像素取 BGR 三通道均值的整数部分（原版 int(mean)），共 240 个值。
    /// </summary>
    public int[] ComputeSignature(IFrameLease frame)
    {
        var pixels = AsPixels(frame);
        lock (_signatureLock)
        {
            using var source = Wrap(pixels);
            Cv2.Resize(source, _thumbnail, new Size(SignatureWidth, SignatureHeight), 0, 0, InterpolationFlags.Area);
            var signature = new int[SignatureWidth * SignatureHeight];
            unsafe
            {
                var data = (byte*)_thumbnail.Data;
                var step = (int)_thumbnail.Step();
                for (var y = 0; y < SignatureHeight; y++)
                {
                    var row = data + y * step;
                    for (var x = 0; x < SignatureWidth; x++)
                    {
                        var pixel = row + x * 4;
                        signature[y * SignatureWidth + x] = (pixel[0] + pixel[1] + pixel[2]) / 3;
                    }
                }
            }

            return signature;
        }
    }

    /// <summary>预处理后的 BGR 像素（测试用，与原版缩放结果逐字节比较）。</summary>
    internal byte[] PreprocessedPixels(IFrameLease frame, FrameSize target)
    {
        var pixels = AsPixels(frame);
        lock (_encodeLock)
        {
            using var source = Wrap(pixels);
            var (width, height) = target.ComputeTarget(pixels.Width, pixels.Height);
            Preprocess(source, width, height);
            var bytes = new byte[width * height * 3];
            for (var row = 0; row < height; row++)
            {
                System.Runtime.InteropServices.Marshal.Copy(_bgr.Data + (nint)row * (nint)_bgr.Step(), bytes, row * width * 3, width * 3);
            }

            return bytes;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _resized.Dispose();
        _bgr.Dispose();
        _thumbnail.Dispose();
    }

    /// <summary>缩放（需要时）并转为 BGR，结果在 <see cref="_bgr"/>。调用方持有 <see cref="_encodeLock"/>。</summary>
    private void Preprocess(Mat source, int width, int height)
    {
        if (width != source.Width || height != source.Height)
        {
            Cv2.Resize(source, _resized, new Size(width, height), 0, 0, InterpolationFlags.Linear);
            Cv2.CvtColor(_resized, _bgr, ColorConversionCodes.BGRA2BGR);
        }
        else
        {
            Cv2.CvtColor(source, _bgr, ColorConversionCodes.BGRA2BGR);
        }
    }

    /// <summary>取得像素访问接口。</summary>
    private static IPixelFrame AsPixels(IFrameLease frame) =>
        frame as IPixelFrame ?? throw new ArgumentException("Frame does not expose pixel data", nameof(frame));

    /// <summary>把帧包装为 Mat，不复制像素。</summary>
    private static Mat Wrap(IPixelFrame pixels) =>
        Mat.FromPixelData(pixels.Height, pixels.Width, MatType.CV_8UC4, pixels.Data, pixels.Stride);
}
