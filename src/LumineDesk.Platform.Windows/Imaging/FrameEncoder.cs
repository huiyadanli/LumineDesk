using System.Diagnostics;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Capture;
using LumineDesk.Platform.Windows.Imaging.Jpeg;
using LumineDesk.Platform.Windows.Imaging.Scaling;

namespace LumineDesk.Platform.Windows.Imaging;

/// <summary>
/// 模型输入的预处理（原版 <c>process_frame</c>）与交接用的画面签名（原版 <c>continuity_observation</c>），
/// 纯 C# 实现，结果与 cv2（OpenCV 4.14 / libjpeg-turbo 3.1.3）逐字节相同（测试中与 OpenCV 对照）：
/// 双线性缩放见 <see cref="LinearResizer"/>，JPEG 见 <see cref="JpegEncoder"/>，签名的区域插值见 <see cref="AreaResizer"/>。
/// <para>
/// 原版先把整帧 BGRA 转为 BGR 再缩放、编码；这里缩放和编码都直接处理 BGRA（各通道独立计算，结果相同），
/// 不需要颜色转换这一步。中间图像复用，不为每帧分配。
/// </para>
/// </summary>
public sealed unsafe class FrameEncoder : IFrameEncoder
{
    /// <summary>签名的宽度。</summary>
    public const int SignatureWidth = 20;

    /// <summary>签名的高度。</summary>
    public const int SignatureHeight = 12;

    /// <summary>保护预处理用的中间图像。</summary>
    private readonly object _encodeLock = new();

    /// <summary>保护签名用的中间图像。</summary>
    private readonly object _signatureLock = new();

    /// <summary>SIMD 档位。</summary>
    private readonly SimdLevel _simd;

    /// <summary>双线性缩放。</summary>
    private readonly LinearResizer _resizer = new();

    /// <summary>JPEG 编码（质量 95，与 cv2.imencode 默认值相同）。</summary>
    private readonly JpegEncoder _jpeg;

    /// <summary>签名用的区域插值。</summary>
    private readonly AreaResizer _area = new();

    /// <summary>签名缩略图（BGRA，20×12），固定地址。</summary>
    private readonly byte[] _thumbnail = GC.AllocateArray<byte>(SignatureWidth * SignatureHeight * 4, pinned: true);

    /// <summary>缩放后的 BGRA，固定地址，按需扩大。</summary>
    private byte[] _resized = [];

    /// <summary>使用当前 CPU 支持的最高 SIMD 档位。</summary>
    public FrameEncoder()
        : this(SimdSupport.Best)
    {
    }

    /// <summary>指定 SIMD 档位（测试和基准用）；超出 CPU 支持的档位时自动降级。</summary>
    internal FrameEncoder(SimdLevel simd)
    {
        _simd = SimdSupport.Clamp(simd);
        _jpeg = new JpegEncoder(JpegEncoder.DefaultQuality, _simd);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">帧不是本平台的截图帧。</exception>
    public EncodedFrame Encode(IFrameLease frame, FrameSize target)
    {
        var pixels = AsPixels(frame);
        lock (_encodeLock)
        {
            // 1. 缩小到目标尺寸（不放大）
            var started = Stopwatch.GetTimestamp();
            var (data, width, height, stride) = Preprocess(pixels, target);
            var resizeMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

            // 2. 直接编码 BGRA
            started = Stopwatch.GetTimestamp();
            var jpeg = _jpeg.Encode(data, width, height, stride, JpegPixelFormat.Bgra32);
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
            fixed (byte* thumbnail = _thumbnail)
            {
                _area.Resize((byte*)pixels.Data, pixels.Width, pixels.Height, pixels.Stride, thumbnail, SignatureWidth, SignatureHeight, _simd);
                var signature = new int[SignatureWidth * SignatureHeight];
                for (var i = 0; i < signature.Length; i++)
                {
                    var pixel = thumbnail + i * 4;
                    signature[i] = (pixel[0] + pixel[1] + pixel[2]) / 3;
                }

                return signature;
            }
        }
    }

    /// <summary>预处理后的 BGRA 像素（测试用，与 OpenCV 的缩放结果逐字节比较），每行紧密排列。</summary>
    internal byte[] PreprocessedPixels(IFrameLease frame, FrameSize target)
    {
        var pixels = AsPixels(frame);
        lock (_encodeLock)
        {
            var (data, width, height, stride) = Preprocess(pixels, target);
            var bytes = new byte[width * height * 4];
            for (var row = 0; row < height; row++)
            {
                new ReadOnlySpan<byte>((byte*)data + (nint)row * stride, width * 4).CopyTo(bytes.AsSpan(row * width * 4));
            }

            return bytes;
        }
    }

    /// <summary>
    /// 缩放（需要时）。返回要编码的像素：尺寸不变时就是原帧，否则是 <see cref="_resized"/>。调用方持有 <see cref="_encodeLock"/>。
    /// </summary>
    private (nint Data, int Width, int Height, int Stride) Preprocess(IPixelFrame pixels, FrameSize target)
    {
        var (width, height) = target.ComputeTarget(pixels.Width, pixels.Height);
        if (width == pixels.Width && height == pixels.Height)
        {
            return (pixels.Data, width, height, pixels.Stride);
        }

        var stride = width * 4;
        if (_resized.Length < stride * height)
        {
            _resized = GC.AllocateArray<byte>(stride * height, pinned: true);
        }

        fixed (byte* resized = _resized)
        {
            _resizer.Resize((byte*)pixels.Data, pixels.Width, pixels.Height, pixels.Stride, resized, width, height, stride, _simd);
            return ((nint)resized, width, height, stride);
        }
    }

    /// <summary>取得像素访问接口。</summary>
    private static IPixelFrame AsPixels(IFrameLease frame) =>
        frame as IPixelFrame ?? throw new ArgumentException("Frame does not expose pixel data", nameof(frame));
}
