namespace LumineDesk.Core.Ports;

/// <summary>
/// 一次运行绑定的游戏环境（Platform 实现）：窗口、截图、输入、计时和人手接管检测。随会话创建和释放。
/// </summary>
public interface IGameEnvironment : IDisposable
{
    /// <summary>游戏窗口。</summary>
    IGameWindow Window { get; }

    /// <summary>键鼠输入。</summary>
    IInputSink Input { get; }

    /// <summary>截图器。</summary>
    IFrameSource Frames { get; }

    /// <summary>图像处理。</summary>
    IFrameEncoder Encoder { get; }

    /// <summary>高精度等待。</summary>
    IPreciseWaiter Waiter { get; }

    /// <summary>人手接管信号。</summary>
    IUserTakeoverSignal Takeover { get; }
}
