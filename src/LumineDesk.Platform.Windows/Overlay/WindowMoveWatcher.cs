using System.Runtime.InteropServices;
using LumineDesk.Platform.Windows.Native;

namespace LumineDesk.Platform.Windows.Overlay;

/// <summary>
/// 监听一个窗口的移动和缩放（BGI <c>Win32GameWindow</c> 的方案）：用 <c>SetWinEventHook</c> 订阅窗口所属进程的
/// <c>EVENT_SYSTEM_MOVESIZESTART/END</c> 和 <c>EVENT_OBJECT_LOCATIONCHANGE</c>，窗口本身的位置变化时触发 <see cref="Moved"/>。
/// 遮罩靠它在拖动游戏窗口时逐帧跟随，不必等下一次轮询。
/// <para>
/// 必须在有消息循环的线程（界面线程）上创建和释放：<c>WINEVENT_OUTOFCONTEXT</c> 的事件经安装线程的消息循环异步投递，
/// 回调也在该线程上执行；解除钩子同样要在这个线程上进行。
/// </para>
/// </summary>
public sealed class WindowMoveWatcher : IDisposable
{
    /// <summary>EVENT_SYSTEM_MOVESIZESTART：开始拖动或缩放。</summary>
    private const uint EventSystemMoveSizeStart = 0x000A;

    /// <summary>EVENT_SYSTEM_MOVESIZEEND：结束拖动或缩放。</summary>
    private const uint EventSystemMoveSizeEnd = 0x000B;

    /// <summary>EVENT_OBJECT_LOCATIONCHANGE：对象的位置或大小变化。</summary>
    private const uint EventObjectLocationChange = 0x800B;

    /// <summary>WINEVENT_OUTOFCONTEXT：事件异步投递到安装线程，回调不会在 SetWindowPos 等调用中同步重入。</summary>
    private const uint WinEventOutOfContext = 0;

    /// <summary>OBJID_WINDOW：窗口本身（排除光标、插入符等子对象）。</summary>
    private const int ObjectIdWindow = 0;

    /// <summary>持有委托引用，防止被 GC 回收后钩子回调到已释放的函数指针。</summary>
    private readonly WinEventProc _proc;

    /// <summary>拖动、缩放事件的钩子。</summary>
    private nint _hookMoveSize;

    /// <summary>位置变化事件的钩子。</summary>
    private nint _hookLocation;

    /// <summary>创建并安装钩子。只订阅窗口所属进程的事件，不接收全系统的 LOCATIONCHANGE（光标、插入符移动也会触发）。</summary>
    /// <param name="window">被监听的窗口。</param>
    public WindowMoveWatcher(nint window)
    {
        Window = window;
        _proc = OnWinEvent;
        User32.GetWindowThreadProcessId(window, out var processId);
        if (processId == 0)
        {
            return;
        }

        var callback = Marshal.GetFunctionPointerForDelegate(_proc);
        _hookMoveSize = User32.SetWinEventHook(EventSystemMoveSizeStart, EventSystemMoveSizeEnd, 0, callback, processId, 0,
            WinEventOutOfContext);
        _hookLocation = User32.SetWinEventHook(EventObjectLocationChange, EventObjectLocationChange, 0, callback, processId, 0,
            WinEventOutOfContext);
    }

    /// <summary>WinEvent 回调。</summary>
    private delegate void WinEventProc(nint hook, uint eventType, nint window, int objectId, int childId, uint eventThread,
        uint eventTime);

    /// <summary>窗口移动、缩放、开始或结束拖动时在安装线程上触发。</summary>
    public event EventHandler? Moved;

    /// <summary>被监听的窗口。</summary>
    public nint Window { get; }

    /// <summary>钩子是否安装成功（窗口已关闭或无法取得进程时为 false，此时只能靠轮询跟随）。</summary>
    public bool IsActive => _hookMoveSize != 0 || _hookLocation != 0;

    /// <inheritdoc />
    public void Dispose()
    {
        if (_hookMoveSize != 0)
        {
            User32.UnhookWinEvent(_hookMoveSize);
            _hookMoveSize = 0;
        }

        if (_hookLocation != 0)
        {
            User32.UnhookWinEvent(_hookLocation);
            _hookLocation = 0;
        }

        Moved = null;
    }

    /// <summary>只转发被监听窗口本身的事件。</summary>
    private void OnWinEvent(nint hook, uint eventType, nint window, int objectId, int childId, uint eventThread, uint eventTime)
    {
        if (objectId != ObjectIdWindow || window != Window)
        {
            return;
        }

        Moved?.Invoke(this, EventArgs.Empty);
    }
}
