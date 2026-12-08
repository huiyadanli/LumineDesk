using LumineDesk.Platform.Windows.Native;

namespace LumineDesk.Platform.Windows.Guard;

/// <summary>
/// 轮询式组合键（修饰键 + 按键）：每 10 ms 读取一次按键状态，不注册全局热键，游戏照常收到按键。
/// 按下时回调一次，松开后才会再次触发。回调在轮询线程上执行。
/// </summary>
public sealed class KeyChordHotkey : IDisposable
{
    /// <summary>VK_CONTROL。</summary>
    public const int VirtualKeyControl = 0x11;

    /// <summary>VK_F11。</summary>
    public const int VirtualKeyF11 = 0x7A;

    /// <summary>VK_F12。</summary>
    public const int VirtualKeyF12 = 0x7B;

    /// <summary>轮询间隔。</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(10);

    /// <summary>关闭信号。</summary>
    private readonly ManualResetEventSlim _closed = new();

    /// <summary>轮询线程。</summary>
    private readonly Thread _thread;

    /// <summary>修饰键的虚拟键码。</summary>
    private readonly int _modifier;

    /// <summary>按键的虚拟键码。</summary>
    private readonly int _key;

    /// <summary>按下时的回调。</summary>
    private readonly Action _onPressed;

    /// <summary>启动轮询。</summary>
    /// <param name="modifier">修饰键的虚拟键码。</param>
    /// <param name="key">按键的虚拟键码。</param>
    /// <param name="threadName">轮询线程名。</param>
    /// <param name="onPressed">按下时调用（在轮询线程上）。</param>
    public KeyChordHotkey(int modifier, int key, string threadName, Action onPressed)
    {
        _modifier = modifier;
        _key = key;
        _onPressed = onPressed;
        _thread = new Thread(Watch) { Name = threadName, IsBackground = true };
        _thread.Start();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _closed.Set();
        _thread.Join(TimeSpan.FromSeconds(1));
        _closed.Dispose();
    }

    /// <summary>轮询循环（边沿检测）。</summary>
    private void Watch()
    {
        var wasPressed = false;
        while (!_closed.Wait(PollInterval))
        {
            var pressed = (User32.GetAsyncKeyState(_modifier) & 0x8000) != 0
                          && (User32.GetAsyncKeyState(_key) & 0x8000) != 0;
            if (pressed && !wasPressed)
            {
                _onPressed();
            }

            wasPressed = pressed;
        }
    }
}
