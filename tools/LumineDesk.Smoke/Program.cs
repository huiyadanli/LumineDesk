using System.Diagnostics;
using System.Globalization;
using LumineDesk.Core.Agent;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Capture;
using LumineDesk.Platform.Windows.Guard;
using LumineDesk.Platform.Windows.Imaging;
using LumineDesk.Platform.Windows.Input;
using LumineDesk.Platform.Windows.Native;
using LumineDesk.Platform.Windows.Timing;
using LumineDesk.Platform.Windows.Window;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LumineDesk.Smoke;

/// <summary>
/// 平台冒烟测试。必须在交互式桌面上运行（ssh 会话中截图、改指针设置都会失败）。
/// 默认不发送任何键鼠输入；mouse、clip 命令会短暂移动或限制鼠标，并在结束时还原。
/// </summary>
internal static class Program
{
    /// <summary>输出目录。</summary>
    private static readonly string OutputDirectory = Path.Combine(Path.GetTempPath(), "lumine-smoke");

    /// <summary>入口。</summary>
    private static int Main(string[] args)
    {
        var command = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
        var target = args.Length > 1 ? args[1] : null;
        try
        {
            switch (command)
            {
                case "windows":
                    ListWindows();
                    return 0;
                case "capture":
                    return Capture(ResolveWindow(target));
                case "timer":
                    Timer();
                    return 0;
                case "pointer":
                    Pointer();
                    return 0;
                case "mouse":
                    Mouse();
                    return 0;
                case "clip":
                    Clip(ResolveWindow(target));
                    return 0;
                case "hook":
                    Hook();
                    return 0;
                default:
                    Console.WriteLine("""
                        LumineDesk.Smoke <command> [window]
                          windows            列出窗口（客户区物理尺寸、DPI、是否可用）
                          capture <window>   用 4 种方式各截图 2 秒，报告帧率、帧龄、编码耗时，保存 PNG
                          timer              高精度计时器：100 次 33.3 ms 等待的误差
                          pointer            关闭指针精确度、速度 10，再还原
                          mouse              关闭精确度后发送相对移动 ±200，检查指针是否移动 200 物理像素
                          clip <window>      把鼠标限制在窗口客户区 5 秒
                          hook               人手接管检测 10 秒：动一下鼠标看是否进入暂停
                        <window> 为进程名（如 YuanShen.exe）或十进制/0x 十六进制的窗口句柄。
                        """);
                    return command == "help" ? 0 : 2;
            }
        }
        catch (Exception exception)
        {
            Console.WriteLine($"FAILED: {exception}");
            return 1;
        }
    }

    /// <summary>列出窗口。</summary>
    private static void ListWindows()
    {
        foreach (var info in new WindowCatalog().List())
        {
            Console.WriteLine($"0x{info.Handle:X8} {info.ClientWidth,5}x{info.ClientHeight,-5} dpi={info.Dpi,-3} " +
                              $"{(info.DpiUnaware ? "unaware " : string.Empty)}{info.ProcessName,-24} {info.Title}" +
                              (info.Error is null ? "  [OK]" : string.Empty));
        }
    }

    /// <summary>按进程名或句柄找到窗口。</summary>
    private static nint ResolveWindow(string? target)
    {
        if (string.IsNullOrEmpty(target))
        {
            throw new ArgumentException("Specify a window: process name or handle");
        }

        if (target.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && long.TryParse(target[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
        {
            return (nint)hex;
        }

        if (long.TryParse(target, out var handle))
        {
            return (nint)handle;
        }

        var matches = new WindowCatalog().Find(new WindowMatch { ProcessName = target });
        if (matches.Count == 0)
        {
            throw new ArgumentException($"No window for {target}");
        }

        var chosen = matches.OrderByDescending(info => info.ClientWidth * info.ClientHeight).First();
        Console.WriteLine($"Window 0x{chosen.Handle:X8} '{chosen.Title}' {chosen.ClientWidth}x{chosen.ClientHeight} dpi={chosen.Dpi}" +
                          (chosen.Error is null ? string.Empty : $"  ({chosen.Error})"));
        return chosen.Handle;
    }

    /// <summary>四种方式各截图 2 秒。</summary>
    private static int Capture(nint window)
    {
        Directory.CreateDirectory(OutputDirectory);
        using var loggers = LoggerFactory.Create(builder => builder.AddSimpleConsole().SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Information));
        using var encoder = new FrameEncoder();
        var failures = 0;
        foreach (var mode in Enum.GetValues<CaptureMode>())
        {
            Console.WriteLine($"== {mode}");
            try
            {
                using var source = CaptureSourceFactory.Create(mode, window, SystemClock.Instance, loggers);
                Thread.Sleep(300);
                var firstId = source.LatestFrameId;
                var started = Stopwatch.GetTimestamp();
                Thread.Sleep(2000);
                var frames = source.LatestFrameId - firstId;
                var seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
                if (source.Error is { } error)
                {
                    throw new InvalidOperationException("capture failed", error);
                }

                using var lease = source.TryAcquireLatest();
                if (lease is null)
                {
                    Console.WriteLine("   no frame (window minimized, occluded content not delivered, or unsupported)");
                    failures++;
                    continue;
                }

                var age = (SystemClock.Instance.Now - lease.CapturedAt) * 1000;
                var encoded = encoder.Encode(lease, FrameSize.Parse("1280x720"));
                var signature = encoder.ComputeSignature(lease);

                // 用程序实际使用的编码器保存（auto：不超过 1920×1080），便于检查指针是否可见
                var path = Path.Combine(OutputDirectory, $"{mode}.jpg");
                File.WriteAllBytes(path, encoder.Encode(lease, FrameSize.Auto).Jpeg);

                Console.WriteLine($"   {lease.Width}x{lease.Height}, {frames / seconds:F1} fps, age {age:F1} ms, " +
                                  $"resize {encoded.ResizeMs:F2} ms, jpeg {encoded.EncodeMs:F2} ms ({encoded.Jpeg.Length / 1024} KiB), " +
                                  $"mean brightness {signature.Average():F0}");
                if (lease.CaptureTiming is { } capture)
                {
                    Console.WriteLine($"   capture before publish {capture.BeforePublishMs:F2} ms, " +
                                      $"GPU submit {capture.GpuCopySubmitMs?.ToString("F2") ?? "n/a"} ms, " +
                                      $"Map wait {capture.MapWaitMs?.ToString("F2") ?? "n/a"} ms, " +
                                      $"CPU copy {capture.CpuCopyMs:F2} ms");
                    if (capture.SourceFrameAt is { } sourceAt)
                    {
                        // 使用取帧时刻，不能把上面的 JPEG 编码和文件写入时间算入源帧龄。
                        var sourceAgeMs = (lease.CapturedAt - sourceAt) * 1000 + age;
                        Console.WriteLine($"   WGC source frame age {sourceAgeMs:F2} ms");
                    }
                }

                Console.WriteLine($"   saved {path}  (check that the mouse pointer is visible when it is over the game)");
            }
            catch (Exception exception)
            {
                failures++;
                Console.WriteLine($"   FAILED: {exception.GetType().Name}: {exception.Message}" +
                                  (exception.InnerException is { } inner ? $" ({inner.Message})" : string.Empty));
            }
        }

        return failures == 0 ? 0 : 1;
    }

    /// <summary>计时器精度。</summary>
    private static void Timer()
    {
        using var waiter = new HighResolutionWaiter(NullLogger<HighResolutionWaiter>.Instance);
        var target = 1000 / 30.0;
        var samples = new List<double>();
        for (var i = 0; i < 100; i++)
        {
            var started = Stopwatch.GetTimestamp();
            waiter.Wait(target / 1000, CancellationToken.None);
            samples.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds - target);
        }

        samples.Sort();
        Console.WriteLine($"33.3 ms wait overshoot: mean {samples.Average():F3} ms, p50 {samples[50]:F3}, " +
                          $"p95 {samples[95]:F3}, max {samples[^1]:F3}, min {samples[0]:F3}");
    }

    /// <summary>修改并还原指针设置。</summary>
    private static void Pointer()
    {
        var guard = new MousePrecisionGuard(Path.Combine(OutputDirectory, "mouse-backup.json"), NullLogger<MousePrecisionGuard>.Instance);
        Console.WriteLine($"before:  {MousePrecisionGuard.Read()}");
        using (guard.Apply())
        {
            Console.WriteLine($"applied: {MousePrecisionGuard.Read()}");
        }

        Console.WriteLine($"after:   {MousePrecisionGuard.Read()}");
    }

    /// <summary>检查相对移动 1 单位等于 1 物理像素。</summary>
    private static void Mouse()
    {
        var guard = new MousePrecisionGuard(Path.Combine(OutputDirectory, "mouse-backup.json"), NullLogger<MousePrecisionGuard>.Instance);
        var input = new ScanCodeInput();
        using (guard.Apply())
        {
            foreach (var delta in new[] { 1, 7, 50, 200 })
            {
                User32.GetCursorPos(out var before);
                input.MoveRelative(delta, delta);
                Thread.Sleep(50);
                User32.GetCursorPos(out var after);
                input.MoveRelative(-delta, -delta);
                Thread.Sleep(50);
                Console.WriteLine($"move ({delta},{delta}) -> pointer moved ({after.X - before.X},{after.Y - before.Y}) physical px" +
                                  (after.X - before.X == delta && after.Y - before.Y == delta ? "  OK" : "  (screen edge or mismatch)"));
            }
        }
    }

    /// <summary>限制鼠标范围 5 秒。</summary>
    private static void Clip(nint window)
    {
        var game = new Win32GameWindow(window);
        Console.WriteLine($"validate: {game.Validate() ?? "OK"}");
        game.RequestForeground();
        Thread.Sleep(500);
        game.SetCursorClip(true);
        User32.GetClipCursor(out var clip);
        Console.WriteLine($"cursor clipped to {clip} for 5 s (game foreground: {game.GetForegroundWindow() == window})");
        Thread.Sleep(5000);
        game.SetCursorClip(false);
        Console.WriteLine("released");
    }

    /// <summary>人手接管检测 10 秒。</summary>
    private static void Hook()
    {
        using var guard = new UserMouseGuard(0.75, NullLogger<UserMouseGuard>.Instance);
        var input = new ScanCodeInput();
        Console.WriteLine("Sending an injected move (must NOT pause)...");
        input.MoveRelative(1, 0);
        input.MoveRelative(-1, 0);
        Thread.Sleep(100);
        Console.WriteLine($"paused after injected move: {guard.IsPaused}");
        Console.WriteLine("Now move the mouse by hand within 10 s.");
        var wasPaused = false;
        var started = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(started).TotalSeconds < 10)
        {
            var paused = guard.IsPaused;
            if (paused != wasPaused)
            {
                Console.WriteLine($"{Stopwatch.GetElapsedTime(started).TotalSeconds,6:F2}s {(paused ? "PAUSED (user input)" : "resumed after 750 ms idle")}");
                wasPaused = paused;
            }

            Thread.Sleep(10);
        }
    }
}
