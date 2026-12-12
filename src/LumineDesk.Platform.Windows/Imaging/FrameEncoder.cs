using System.Diagnostics;
using System.Runtime.InteropServices;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Capture;

namespace LumineDesk.Platform.Windows.Imaging;

/// <summary>
/// 模型输入的预处理（原版 <c>process_frame</c>）与交接用的画面签名（原版 <c>continuity_observation</c>），
/// 缩放、颜色转换和 JPEG 编码全部使用本地裁剪编译的 OpenCV。
/// <para>
/// 原版先缩放 BGRA，再对小图转为 BGR；各通道独立计算，与整帧先转 BGR 的结果相同。
/// 原帧只包装为 Mat，不复制像素；中间图像复用，不为每帧分配。
/// </para>
/// </summary>
public sealed class FrameEncoder : IFrameEncoder, IDisposable
{
    /// <summary>签名的宽度。</summary>
    public const int SignatureWidth = 20;

    /// <summary>签名的高度。</summary>
    public const int SignatureHeight = 12;

    /// <summary>保护预处理用的中间图像。</summary>
    private readonly object _encodeLock = new();

    /// <summary>保护签名用的中间图像。</summary>
    private readonly object _signatureLock = new();

    /// <summary>预处理和 JPEG 编码的原生工作区。</summary>
    private readonly OpenCvWorkspace _encodeWorkspace;

    /// <summary>独立的签名工作区，允许动作线程与推理线程并行处理。</summary>
    private readonly OpenCvWorkspace _signatureWorkspace;

    /// <summary>是否已释放工作区；分别在两把锁内检查。</summary>
    private bool _disposed;

    /// <summary>创建当前会话独享的 OpenCV 工作区。</summary>
    public FrameEncoder()
    {
        _encodeWorkspace = new OpenCvWorkspace();
        try
        {
            _signatureWorkspace = new OpenCvWorkspace();
        }
        catch
        {
            _encodeWorkspace.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">帧不是本平台的截图帧。</exception>
    public EncodedFrame Encode(IFrameLease frame, FrameSize target)
    {
        var pixels = AsPixels(frame);
        lock (_encodeLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var (width, height) = target.ComputeTarget(pixels.Width, pixels.Height);

            // 1. 缩小到目标尺寸（不放大），再转为 BGR。
            var started = Stopwatch.GetTimestamp();
            Preprocess(pixels, width, height, out _, out _);
            var resizeMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

            // 2. JPEG 编码，参数与 cv2.imencode(".jpg") 的默认值相同（质量 95）。
            started = Stopwatch.GetTimestamp();
            Check(OpenCvNative.Encode(_encodeWorkspace, out var data, out var length), _encodeWorkspace);
            var jpeg = new byte[length];
            Marshal.Copy(data, jpeg, 0, length);
            var encodeMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            return new EncodedFrame(jpeg, width, height, resizeMs, encodeMs);
        }
    }

    /// <summary>
    /// 画面签名：区域插值缩到 20×12，每个像素取 BGR 三通道均值的整数部分（原版 int(mean)），共 240 个值。
    /// </summary>
    public unsafe int[] ComputeSignature(IFrameLease frame)
    {
        var pixels = AsPixels(frame);
        lock (_signatureLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var signature = new int[SignatureWidth * SignatureHeight];
            fixed (int* output = signature)
            {
                Check(OpenCvNative.Signature(_signatureWorkspace, pixels.Data, pixels.Width, pixels.Height,
                    (nuint)pixels.Stride, output, signature.Length), _signatureWorkspace);
            }

            return signature;
        }
    }

    /// <summary>预处理后的 BGR 像素（测试用，与原版缩放结果逐字节比较），每行紧密排列。</summary>
    internal byte[] PreprocessedPixels(IFrameLease frame, FrameSize target)
    {
        var pixels = AsPixels(frame);
        lock (_encodeLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var (width, height) = target.ComputeTarget(pixels.Width, pixels.Height);
            Preprocess(pixels, width, height, out var data, out var stride);
            var bytes = new byte[checked(width * height * 3)];
            for (var row = 0; row < height; row++)
            {
                Marshal.Copy(data + (nint)((nuint)row * stride), bytes, row * width * 3, width * 3);
            }

            return bytes;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // 固定锁顺序，等待正在执行的操作结束后再释放原生 Mat。
        lock (_encodeLock)
        lock (_signatureLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _encodeWorkspace.Dispose();
            _signatureWorkspace.Dispose();
        }
    }

    /// <summary>缩放（需要时）并转为 BGR；调用方持有 <see cref="_encodeLock"/>。</summary>
    private void Preprocess(IPixelFrame pixels, int width, int height, out nint data, out nuint stride) =>
        Check(OpenCvNative.Preprocess(_encodeWorkspace, pixels.Data, pixels.Width, pixels.Height,
            (nuint)pixels.Stride, width, height, out data, out stride), _encodeWorkspace);

    /// <summary>在工作区仍持锁时复制原生错误信息，将其转换为托管异常。</summary>
    private static void Check(int status, OpenCvWorkspace workspace)
    {
        if (status != 0)
        {
            throw new InvalidOperationException(Marshal.PtrToStringUTF8(OpenCvNative.Error(workspace)) ?? "OpenCV operation failed");
        }
    }

    /// <summary>取得像素访问接口。</summary>
    private static IPixelFrame AsPixels(IFrameLease frame) =>
        frame as IPixelFrame ?? throw new ArgumentException("Frame does not expose pixel data", nameof(frame));
}
