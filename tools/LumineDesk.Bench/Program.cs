using System.Diagnostics;
using System.Runtime.Intrinsics.X86;
using LumineDesk.Platform.Windows.Imaging;
using LumineDesk.Platform.Windows.Imaging.Jpeg;
using OpenCvSharp;

namespace LumineDesk.Bench;

/// <summary>
/// 图像处理基准：默认比较 JPEG 编码（单线程，OpenCV 与 C# 编码器）；<c>stages</c> 分阶段计时 JPEG；
/// <c>scaling</c> 比较缩放、签名和整个帧编码（见 <see cref="ScalingBench"/>）。
/// 每个变体先校验输出与 OpenCV 逐字节相同，再计时。
/// 用法：<c>dotnet run -c Release --project tools/LumineDesk.Bench [-- [stages|scaling] [--cpu N]]</c>，默认把计时线程绑定到逻辑 CPU 0。
/// </summary>
internal static class Program
{
    /// <summary>每轮次数。</summary>
    private const int Iterations = 100;

    /// <summary>轮数；各变体按轮交替运行，减少频率和温度漂移的影响。</summary>
    private const int Rounds = 6;

    /// <summary>入口。</summary>
    private static int Main(string[] args)
    {
        // 计时线程绑定到一个逻辑 CPU（默认 0）：大小核 CPU 上线程在性能核和能效核之间迁移会让结果波动很大。
        // 只绑定当前线程，不绑定进程，否则 JIT 的后台编译线程抢不到 CPU，代码一直停在未优化的第一层
        var cpu = 0;
        var cpuIndex = Array.IndexOf(args, "--cpu");
        if (cpuIndex >= 0 && cpuIndex + 1 < args.Length)
        {
            cpu = int.Parse(args[cpuIndex + 1], System.Globalization.CultureInfo.InvariantCulture);
            args = args.Where((_, i) => i != cpuIndex && i != cpuIndex + 1).ToArray();
        }

        SetThreadAffinityMask(GetCurrentThread(), (nuint)(1UL << cpu));
        Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High;
        Thread.CurrentThread.Priority = ThreadPriority.Highest;
        Cv2.SetNumThreads(1);
        Console.WriteLine($"OpenCV {Cv2.GetVersionString()}, .NET {Environment.Version}, AVX2={Avx2.IsSupported}, 单线程，绑定 CPU {cpu}");
        Console.WriteLine();

        if (args.Length > 0 && args[0] == "scaling")
        {
            return ScalingBench.Run() ? 0 : 1;
        }

        if (args.Length > 0 && args[0] == "stages")
        {
            foreach (var content in new[] { "typical", "detailed" })
            {
                using var frame = CreateFrame(content);
                using var resized = new Mat();
                Cv2.Resize(frame, resized, new Size(1280, 720), 0, 0, InterpolationFlags.Linear);
                StageBench.Run(resized, content);
            }

            return 0;
        }

        var failed = false;
        foreach (var content in new[] { "typical", "detailed" })
        {
            using var source = CreateFrame(content);
            foreach (var (width, height) in new[] { (1280, 720), (960, 540), (640, 360) })
            {
                failed |= !Run(source, content, width, height);
            }
        }

        return failed ? 1 : 0;
    }

    /// <summary>对一种画面和尺寸运行全部变体。</summary>
    private static bool Run(Mat source, string content, int width, int height)
    {
        using var bgra = new Mat();
        Cv2.Resize(source, bgra, new Size(width, height), 0, 0, InterpolationFlags.Linear);
        using var bgrScratch = new Mat();
        using var bgr = new Mat();
        Cv2.CvtColor(bgra, bgr, ColorConversionCodes.BGRA2BGR);

        var avx2 = new JpegEncoder(JpegEncoder.DefaultQuality, SimdLevel.Avx2);
        var sse = new JpegEncoder(JpegEncoder.DefaultQuality, SimdLevel.Sse41);
        var scalar = new JpegEncoder(JpegEncoder.DefaultQuality, SimdLevel.None);
        var bgraStride = (int)bgra.Step();
        var bgrStride = (int)bgr.Step();

        var variants = new (string Name, Func<byte[]> Encode)[]
        {
            ("OpenCV  BGRA→BGR + imencode（现状）", () =>
            {
                Cv2.CvtColor(bgra, bgrScratch, ColorConversionCodes.BGRA2BGR);
                Cv2.ImEncode(".jpg", bgrScratch, out var jpeg);
                return jpeg;
            }),
            ("OpenCV  imencode(BGRA)", () =>
            {
                Cv2.ImEncode(".jpg", bgra, out var jpeg);
                return jpeg;
            }),
            ($"C#      {avx2.Simd} Encode(BGRA)", () => avx2.Encode(bgra.Data, width, height, bgraStride, JpegPixelFormat.Bgra32)),
            ($"C#      {avx2.Simd} Encode(BGR)", () => avx2.Encode(bgr.Data, width, height, bgrStride, JpegPixelFormat.Bgr24)),
            ($"C#      {sse.Simd} Encode(BGRA)", () => sse.Encode(bgra.Data, width, height, bgraStride, JpegPixelFormat.Bgra32)),
            ($"C#      {scalar.Simd} Encode(BGRA)", () => scalar.Encode(bgra.Data, width, height, bgraStride, JpegPixelFormat.Bgra32)),
        };

        // 1. 校验：全部与 OpenCV 现状的输出逐字节相同
        var reference = variants[0].Encode();
        var ok = true;
        foreach (var (name, encode) in variants)
        {
            if (!encode().AsSpan().SequenceEqual(reference))
            {
                Console.WriteLine($"  输出不一致：{name}");
                ok = false;
            }
        }

        Console.WriteLine($"{content} {width}x{height}  JPEG {reference.Length / 1024.0:F0} KB  {(ok ? "输出全部一致" : "存在不一致")}");

        // 2. 预热（让 JIT 进入优化编译），然后按轮交替计时
        foreach (var (_, encode) in variants)
        {
            for (var i = 0; i < 300; i++)
            {
                encode();
            }
        }

        var samples = variants.Select(_ => new List<double>()).ToArray();
        for (var round = 0; round < Rounds; round++)
        {
            for (var v = 0; v < variants.Length; v++)
            {
                var encode = variants[v].Encode;
                for (var i = 0; i < Iterations; i++)
                {
                    var started = Stopwatch.GetTimestamp();
                    encode();
                    samples[v].Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                }
            }
        }

        var baseline = Percentile(samples[0], 0.5);
        for (var v = 0; v < variants.Length; v++)
        {
            var p50 = Percentile(samples[v], 0.5);
            Console.WriteLine($"  {variants[v].Name,-36} p50 {p50,6:F3} ms  p95 {Percentile(samples[v], 0.95),6:F3} ms  {baseline / p50,5:F2}x");
        }

        Console.WriteLine();
        return ok;
    }

    /// <summary>
    /// 生成 1920×1080 BGRA 测试画面。typical：平滑渐变加小幅噪声，接近游戏画面；
    /// detailed：与金标测试相同的高频纹理，是 JPEG 的高负载情况。
    /// </summary>
    private static Mat CreateFrame(string content)
    {
        var mat = new Mat(1080, 1920, MatType.CV_8UC4);
        var random = new Random(1);
        unsafe
        {
            var data = (byte*)mat.Data;
            var step = (int)mat.Step();
            for (var y = 0; y < 1080; y++)
            {
                for (var x = 0; x < 1920; x++)
                {
                    var p = data + y * step + x * 4;
                    if (content == "typical")
                    {
                        p[0] = (byte)((x / 8 + random.Next(24)) & 255);
                        p[1] = (byte)((y / 5 + random.Next(24)) & 255);
                        p[2] = (byte)(((x + y) / 12 + random.Next(24)) & 255);
                    }
                    else
                    {
                        var hashed = unchecked((uint)x * 73856093u) ^ unchecked((uint)y * 19349663u);
                        p[0] = (byte)((x * 3 + y * 5) & 255);
                        p[1] = (byte)((hashed >> 8) & 255);
                        p[2] = (byte)(((x ^ y) * 11) & 255);
                    }

                    p[3] = 255;
                }
            }
        }

        return mat;
    }

    /// <summary>当前线程的伪句柄。</summary>
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    /// <summary>设置线程可运行的逻辑 CPU。</summary>
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern nuint SetThreadAffinityMask(nint thread, nuint mask);

    /// <summary>百分位（最近秩）。</summary>
    internal static double Percentile(List<double> values, double fraction)
    {
        var sorted = values.Order().ToArray();
        return sorted[Math.Min(sorted.Length - 1, (int)(fraction * sorted.Length))];
    }
}
