using System.Diagnostics;
using System.Runtime.InteropServices;
using LumineDesk.Core.Configuration;
using LumineDesk.Platform.Windows.Capture;
using LumineDesk.Platform.Windows.Imaging;
using LumineDesk.Platform.Windows.Imaging.Scaling;
using LumineDesk.Platform.Windows.Tests.Imaging;
using OpenCvSharp;

namespace LumineDesk.Bench;

/// <summary>
/// 缩放、签名和整个帧编码的基准：C#（单线程）与 OpenCV 比较。
/// OpenCV 的缩放默认多线程（生产路径没有限制线程数），所以 OpenCV 分单线程和默认线程数两项。
/// 每项先校验输出相同，再计时。
/// </summary>
internal static unsafe class ScalingBench
{
    /// <summary>一个计时项。</summary>
    /// <param name="Name">名称。</param>
    /// <param name="Run">运行一次，返回输出（用于校验）。</param>
    /// <param name="OpenCvThreads">运行时 OpenCV 使用的线程数（1 或默认）。</param>
    private sealed record Variant(string Name, Func<byte[]> Run, bool OpenCvThreads = false);

    /// <summary>运行全部场景。</summary>
    public static bool Run()
    {
        var ok = true;
        using var pool = new FrameBufferPool();
        foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440), (1366, 768) })
        {
            using var frame = CreateFrame(pool, width, height);
            foreach (var target in new[] { "1280x720", "960x540", "auto" })
            {
                var (tw, th) = FrameSize.Parse(target).ComputeTarget(width, height);
                if (tw != width || th != height)
                {
                    ok &= Resize(frame, tw, th);
                }
            }

            ok &= Signature(frame);
            ok &= Pipeline(frame, FrameSize.Parse("1280x720"));
        }

        return ok;
    }

    /// <summary>双线性缩放。</summary>
    private static bool Resize(CapturedFrame frame, int targetWidth, int targetHeight)
    {
        using var source = Mat.FromPixelData(frame.Height, frame.Width, MatType.CV_8UC4, frame.Data, frame.Stride);
        using var resized = new Mat();
        var output = GC.AllocateArray<byte>(targetWidth * targetHeight * 4, pinned: true);
        var resizers = Enum.GetValues<SimdLevel>().Select(_ => new LinearResizer()).ToArray();

        byte[] OpenCv()
        {
            Cv2.Resize(source, resized, new Size(targetWidth, targetHeight), 0, 0, InterpolationFlags.Linear);
            var bytes = new byte[targetWidth * targetHeight * 4];
            Marshal.Copy(resized.Data, bytes, 0, bytes.Length);
            return bytes;
        }

        byte[] CSharp(SimdLevel simd)
        {
            fixed (byte* target = output)
            {
                resizers[(int)simd].Resize((byte*)frame.Data, frame.Width, frame.Height, frame.Stride, target, targetWidth, targetHeight, targetWidth * 4, simd);
            }

            return output;
        }

        var half = ResizeScale.IsExactHalf(frame.Width, frame.Height, targetWidth, targetHeight) ? "（恰好一半）" : "";
        return Measure($"缩放 {frame.Width}x{frame.Height} → {targetWidth}x{targetHeight}{half}", Variants(OpenCv, CSharp));
    }

    /// <summary>签名的区域插值（20×12）。</summary>
    private static bool Signature(CapturedFrame frame)
    {
        using var source = Mat.FromPixelData(frame.Height, frame.Width, MatType.CV_8UC4, frame.Data, frame.Stride);
        using var thumbnail = new Mat();
        var output = GC.AllocateArray<byte>(20 * 12 * 4, pinned: true);
        var resizers = Enum.GetValues<SimdLevel>().Select(_ => new AreaResizer()).ToArray();

        byte[] OpenCv()
        {
            Cv2.Resize(source, thumbnail, new Size(20, 12), 0, 0, InterpolationFlags.Area);
            var bytes = new byte[20 * 12 * 4];
            Marshal.Copy(thumbnail.Data, bytes, 0, bytes.Length);
            return bytes;
        }

        byte[] CSharp(SimdLevel simd)
        {
            fixed (byte* target = output)
            {
                resizers[(int)simd].Resize((byte*)frame.Data, frame.Width, frame.Height, frame.Stride, target, 20, 12, simd);
            }

            return output;
        }

        var kind = ResizeScale.Of(frame.Width, 20).IsInteger && ResizeScale.Of(frame.Height, 12).IsInteger ? "整数倍" : "非整数倍";
        return Measure($"签名 {frame.Width}x{frame.Height} → 20x12（{kind}）", Variants(OpenCv, CSharp));
    }

    /// <summary>整个帧编码（缩放 + JPEG）：OpenCV 实现按生产路径（默认线程数）运行。</summary>
    private static bool Pipeline(CapturedFrame frame, FrameSize size)
    {
        using var opencv = new OpenCvFrameEncoder();
        var encoders = Enum.GetValues<SimdLevel>().Select(simd => new FrameEncoder(simd)).ToArray();
        var variants = new List<Variant>
        {
            new("OpenCV  OpenCvFrameEncoder（单线程）", () => opencv.Encode(frame, size).Jpeg),
            new("OpenCV  OpenCvFrameEncoder（默认线程，现状）", () => opencv.Encode(frame, size).Jpeg, OpenCvThreads: true),
        };
        variants.AddRange(Enum.GetValues<SimdLevel>().Reverse().Select(simd =>
            new Variant($"C#      FrameEncoder {SimdSupport.Clamp(simd)}", () => encoders[(int)simd].Encode(frame, size).Jpeg)));
        var (tw, th) = size.ComputeTarget(frame.Width, frame.Height);
        return Measure($"帧编码 {frame.Width}x{frame.Height} → {tw}x{th}（缩放 + JPEG）", variants, baseline: 1);
    }

    /// <summary>OpenCV 单线程、OpenCV 默认线程、C# 三个档位。</summary>
    private static List<Variant> Variants(Func<byte[]> opencv, Func<SimdLevel, byte[]> csharp)
    {
        var variants = new List<Variant>
        {
            new("OpenCV  单线程", opencv),
            new("OpenCV  默认线程（现状）", opencv, OpenCvThreads: true),
        };
        variants.AddRange(Enum.GetValues<SimdLevel>().Reverse().Select(simd => new Variant($"C#      {SimdSupport.Clamp(simd)}（单线程）", () => csharp(simd))));
        return variants;
    }

    /// <summary>校验后计时，相对 <paramref name="baseline"/> 项给出倍数。</summary>
    private static bool Measure(string title, List<Variant> variants, int baseline = 1)
    {
        var reference = variants[0].Run().ToArray();
        var ok = variants.All(variant => WithThreads(variant, () => variant.Run().AsSpan().SequenceEqual(reference)));
        Console.WriteLine($"{title}  {(ok ? "输出全部一致" : "存在不一致")}");

        // 预热后分轮交替计时
        foreach (var variant in variants)
        {
            WithThreads(variant, () =>
            {
                for (var i = 0; i < 100; i++)
                {
                    variant.Run();
                }

                return true;
            });
        }

        var samples = variants.Select(_ => new List<double>()).ToArray();
        for (var round = 0; round < 6; round++)
        {
            for (var v = 0; v < variants.Count; v++)
            {
                var variant = variants[v];
                WithThreads(variant, () =>
                {
                    for (var i = 0; i < 50; i++)
                    {
                        var started = Stopwatch.GetTimestamp();
                        variant.Run();
                        samples[v].Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                    }

                    return true;
                });
            }
        }

        var reference50 = Program.Percentile(samples[baseline], 0.5);
        for (var v = 0; v < variants.Count; v++)
        {
            var p50 = Program.Percentile(samples[v], 0.5);
            Console.WriteLine($"  {variants[v].Name,-40} p50 {p50,7:F3} ms  p95 {Program.Percentile(samples[v], 0.95),7:F3} ms  {reference50 / p50,5:F2}x");
        }

        Console.WriteLine();
        return ok;
    }

    /// <summary>按计时项的要求设置 OpenCV 线程数后运行，之后恢复为单线程。</summary>
    private static bool WithThreads(Variant variant, Func<bool> action)
    {
        Cv2.SetNumThreads(variant.OpenCvThreads ? -1 : 1);
        try
        {
            return action();
        }
        finally
        {
            Cv2.SetNumThreads(1);
        }
    }

    /// <summary>与金标测试相同的高频纹理画面（缩放的输出与内容无关，耗时也基本无关）。</summary>
    private static CapturedFrame CreateFrame(FrameBufferPool pool, int width, int height)
    {
        var buffer = pool.Rent(width, height);
        var pixels = buffer.Pixels;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var hashed = unchecked((uint)x * 73856093u) ^ unchecked((uint)y * 19349663u);
                var offset = y * buffer.Stride + x * 4;
                pixels[offset] = (byte)((x * 3 + y * 5) & 255);
                pixels[offset + 1] = (byte)((hashed >> 8) & 255);
                pixels[offset + 2] = (byte)(((x ^ y) * 11) & 255);
                pixels[offset + 3] = 255;
            }
        }

        return new CapturedFrame(buffer, 1, 0, 0);
    }
}
