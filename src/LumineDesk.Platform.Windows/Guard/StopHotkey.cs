namespace LumineDesk.Platform.Windows.Guard;

/// <summary>
/// Ctrl+F12 停止热键（原版 <c>StopController</c>）：轮询按键状态，不注册全局热键，游戏照常收到按键。
/// 只报告“按下了”，由应用层决定停止哪个会话。松开后才会再次触发。
/// </summary>
public sealed class StopHotkey : IDisposable
{
    /// <summary>组合键轮询。</summary>
    private readonly KeyChordHotkey _chord;

    /// <summary>启动轮询。</summary>
    /// <param name="onPressed">按下 Ctrl+F12 时调用（在轮询线程上）。</param>
    public StopHotkey(Action onPressed)
    {
        _chord = new KeyChordHotkey(KeyChordHotkey.VirtualKeyControl, KeyChordHotkey.VirtualKeyF12, "lumine-stop-hotkey", onPressed);
    }

    /// <inheritdoc />
    public void Dispose() => _chord.Dispose();
}
