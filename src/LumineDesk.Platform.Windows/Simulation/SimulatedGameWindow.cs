using LumineDesk.Core.Ports;

namespace LumineDesk.Platform.Windows.Simulation;

/// <summary>
/// 模拟游戏窗口：始终可用、始终在前台，不操作任何真实窗口。
/// 句柄可以是运行页选中的任意窗口（只用于遮罩定位），也可以为 0。
/// </summary>
public sealed class SimulatedGameWindow : IGameWindow
{
    /// <summary>创建模拟窗口。</summary>
    /// <param name="handle">遮罩跟随的窗口句柄，可以为 0。</param>
    public SimulatedGameWindow(nint handle)
    {
        Handle = handle;
    }

    /// <inheritdoc />
    public nint Handle { get; }

    /// <inheritdoc />
    public string Title => "Simulated game";

    /// <inheritdoc />
    public string? Validate() => null;

    /// <inheritdoc />
    public bool IsMinimized() => false;

    /// <summary>始终返回自身句柄：模拟环境中游戏永远在前台，切到主界面调试时不会因失焦而结束。</summary>
    public nint GetForegroundWindow() => Handle;

    /// <inheritdoc />
    public void Restore()
    {
    }

    /// <inheritdoc />
    public void RequestForeground()
    {
    }

    /// <summary>不限制鼠标范围（调试时需要操作主界面）。</summary>
    public void SetCursorClip(bool enabled)
    {
    }
}
