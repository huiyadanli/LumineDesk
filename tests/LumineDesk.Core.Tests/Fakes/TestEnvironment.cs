using LumineDesk.Core.Agent;
using LumineDesk.Core.Ports;
using Microsoft.Extensions.Logging.Abstractions;

namespace LumineDesk.Core.Tests.Fakes;

/// <summary>
/// 一套用假 Port 组装的游戏控制器，时间参数缩短以加快测试。
/// </summary>
public sealed class TestEnvironment : IDisposable
{
    /// <summary>创建环境。</summary>
    public TestEnvironment(GameControllerOptions? options = null, IClock? clock = null)
    {
        Clock = clock ?? SystemClock.Instance;
        Frames = new FakeFrames(Clock);
        Options = options ?? new GameControllerOptions
        {
            ActionDurationSeconds = 0.005,
            RefocusSeconds = 0.1,
            FocusWaitSeconds = 0.3,
            FirstFrameTimeoutSeconds = 0.5,
            MaxFrameAgeSeconds = 2,
        };
        Game = new GameController(Options, Window, Input, Frames, Encoder, new FakeWaiter(), Clock, Stop, Monitor,
            NullLogger.Instance);
    }

    /// <summary>时钟。</summary>
    public IClock Clock { get; }

    /// <summary>时间参数。</summary>
    public GameControllerOptions Options { get; }

    /// <summary>窗口。</summary>
    public FakeWindow Window { get; } = new();

    /// <summary>输入。</summary>
    public FakeInput Input { get; } = new();

    /// <summary>截图。</summary>
    public FakeFrames Frames { get; }

    /// <summary>编码器。</summary>
    public FakeEncoder Encoder { get; } = new();

    /// <summary>停止信号。</summary>
    public StopSignal Stop { get; } = new();

    /// <summary>监视器。</summary>
    public RecordingMonitor Monitor { get; } = new();

    /// <summary>游戏控制器。</summary>
    public GameController Game { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        Stop.Dispose();
    }
}
