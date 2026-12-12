using System.Diagnostics;
using System.Runtime.InteropServices;
using LumineDesk.Core.Configuration;
using LumineDesk.Platform.Windows.Capture;
using LumineDesk.Platform.Windows.Imaging;

namespace LumineDesk.Bench;

/// <summary>
/// 本地裁剪版 OpenCV 的生产路径基准：预处理、JPEG 与画面签名。
/// 用法：<c>dotnet run -c Release --project tools/LumineDesk.Bench [-- --cpu N]</c>。
/// </summary>
internal static class Program
{
    /// <summary>每项测量次数。</summary>
    private const int Iterations = 100;

    /// <summary>入口。</summary>
    private static void Main(string[] args)
    {
        // 计时线程绑定到一个逻辑 CPU（默认 0）：大小核 CPU 上线程在性能核和能效核之间迁移会让结果波动很大。
        // 只绑定当前线程，不绑定进程，否则 JIT 的后台编译线程抢不到 CPU，代码一直停在未优化的第一层。
        var cpuIndex = Array.IndexOf(args, "--cpu");
        var cpu = cpuIndex >= 0 && cpuIndex + 1 < args.Length ? int.Parse(args[cpuIndex + 1]) : 0;
        if (cpu is < 0 or > 63)
        {
            throw new ArgumentOutOfRangeException(nameof(args), "CPU index must be between 0 and 63");
        }

        SetThreadAffinityMask(GetCurrentThread(), (nuint)(1UL << cpu));
        Console.WriteLine($"本地裁剪版 OpenCV，.NET {Environment.Version}，调用线程绑定 CPU {cpu}，{Iterations} 次/项");
        using var pool = new FrameBufferPool();
        using var encoder = new FrameEncoder();
        foreach (var content in new[] { "typical", "detailed" })
        {
            using var frame = CreateFrame(pool, content);
            foreach (var target in new[] { "1280x720", "960x540", "864x480", "auto" })
            {
                var size = FrameSize.Parse(target);
                for (var i = 0; i < 10; i++)
                {
                    encoder.Encode(frame, size);
                    encoder.ComputeSignature(frame);
                }

                var resize = new List<double>();
                var jpeg = new List<double>();
                var signature = new List<double>();
                var bytes = 0;
                for (var i = 0; i < Iterations; i++)
                {
                    var encoded = encoder.Encode(frame, size);
                    resize.Add(encoded.ResizeMs);
                    jpeg.Add(encoded.EncodeMs);
                    bytes = encoded.Jpeg.Length;
                    var started = Stopwatch.GetTimestamp();
                    encoder.ComputeSignature(frame);
                    signature.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                }

                Console.WriteLine($"{content,-8} {target,-9} JPEG {bytes / 1024.0:F0} KiB");
                Report("缩放 + BGR", resize);
                Report("JPEG", jpeg);
                Report("签名", signature);
            }
        }
    }

    /// <summary>报告 P50 / P95，避免只给平均值掩盖抖动。</summary>
    private static void Report(string label, List<double> values)
    {
        values.Sort();
        Console.WriteLine($"  {label,-10} P50 {values[values.Count / 2]:F3} ms  P95 {values[(int)(values.Count * 0.95)]:F3} ms");
    }

    /// <summary>
    /// 生成 1920×1080 BGRA 测试画面。typical：平滑渐变加小幅噪声，接近游戏画面；
    /// detailed：与金标测试相同的高频纹理，是 JPEG 的高负载情况。
    /// </summary>
    private static CapturedFrame CreateFrame(FrameBufferPool pool, string content)
    {
        var buffer = pool.Rent(1920, 1080);
        var pixels = buffer.Pixels;
        var random = new Random(1);
        for (var y = 0; y < 1080; y++)
        {
            for (var x = 0; x < 1920; x++)
            {
                var offset = y * buffer.Stride + x * 4;
                if (content == "typical")
                {
                    pixels[offset] = (byte)((x / 8 + random.Next(24)) & 255);
                    pixels[offset + 1] = (byte)((y / 5 + random.Next(24)) & 255);
                    pixels[offset + 2] = (byte)(((x + y) / 12 + random.Next(24)) & 255);
                }
                else
                {
                    var hashed = unchecked((uint)x * 73856093u) ^ unchecked((uint)y * 19349663u);
                    pixels[offset] = (byte)((x * 3 + y * 5) & 255);
                    pixels[offset + 1] = (byte)((hashed >> 8) & 255);
                    pixels[offset + 2] = (byte)(((x ^ y) * 11) & 255);
                }

                pixels[offset + 3] = 255;
            }
        }

        return new CapturedFrame(buffer, 1, 0, 0);
    }

    /// <summary>当前线程的伪句柄。</summary>
    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    /// <summary>限制当前线程可运行的逻辑 CPU。</summary>
    [DllImport("kernel32.dll")]
    private static extern nuint SetThreadAffinityMask(nint thread, nuint mask);
}
