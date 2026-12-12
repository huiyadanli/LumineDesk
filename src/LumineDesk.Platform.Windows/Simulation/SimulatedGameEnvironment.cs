using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Guard;
using LumineDesk.Platform.Windows.Imaging;
using LumineDesk.Platform.Windows.Timing;

namespace LumineDesk.Platform.Windows.Simulation;

/// <summary>
/// 模拟游戏环境（调试界面用）：画面由 <see cref="SimulatedCaptureSource"/> 生成，输入只记录不发送，窗口始终在前台。
/// 编码器、高精度等待和人手接管检测使用真实实现，耗时统计和接管暂停与真实运行一致。
/// </summary>
public sealed class SimulatedGameEnvironment : IGameEnvironment
{
    /// <summary>截图器。</summary>
    private readonly SimulatedCaptureSource _frames;

    /// <summary>高精度等待。</summary>
    private readonly HighResolutionWaiter _waiter;

    /// <summary>人手接管检测。</summary>
    private readonly UserMouseGuard _takeover;

    /// <summary>拥有原生 OpenCV 工作区的编码器。</summary>
    private readonly FrameEncoder _encoder;

    /// <summary>组装环境，取得各组件的所有权。</summary>
    internal SimulatedGameEnvironment(SimulatedGameWindow window, SimulatedInput input, SimulatedCaptureSource frames,
        FrameEncoder encoder, HighResolutionWaiter waiter, UserMouseGuard takeover)
    {
        Window = window;
        Input = input;
        _frames = frames;
        _encoder = encoder;
        _waiter = waiter;
        _takeover = takeover;
    }

    /// <inheritdoc />
    public IGameWindow Window { get; }

    /// <inheritdoc />
    public IInputSink Input { get; }

    /// <inheritdoc />
    public IFrameSource Frames => _frames;

    /// <inheritdoc />
    public IFrameEncoder Encoder => _encoder;

    /// <inheritdoc />
    public IPreciseWaiter Waiter => _waiter;

    /// <inheritdoc />
    public IUserTakeoverSignal Takeover => _takeover;

    /// <inheritdoc />
    public void Dispose()
    {
        _takeover.Dispose();
        _frames.Dispose();
        _waiter.Dispose();
        _encoder.Dispose();
    }
}
