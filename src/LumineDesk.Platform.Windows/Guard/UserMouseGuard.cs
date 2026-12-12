using System.Diagnostics;
using System.Runtime.InteropServices;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Native;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Platform.Windows.Guard;

/// <summary>
/// 人手接管检测（原版 <c>UserMouseGuard</c>）：低级鼠标钩子发现物理鼠标操作（忽略 SendInput 注入的事件）后，
/// 暂停到最后一次物理操作之后 <see cref="PauseSeconds"/> 秒。钩子在专用线程上运行消息循环，不受界面卡顿影响。
/// 暂停时长为 0 时不安装钩子（“不影响模拟操作”）。
/// </summary>
public sealed class UserMouseGuard : IUserTakeoverSignal, IDisposable
{
    /// <summary>WH_MOUSE_LL。</summary>
    private const int WhMouseLowLevel = 14;

    /// <summary>WM_QUIT。</summary>
    private const uint WmQuit = 0x0012;

    /// <summary>LLMHF_INJECTED | LLMHF_LOWER_IL_INJECTED。</summary>
    private const uint InjectedFlags = 0x1 | 0x2;

    /// <summary>视为人手操作的消息：移动、左中右键按下、滚轮（与原版相同）。</summary>
    private static readonly uint[] TrackedMessages = [0x0200, 0x0201, 0x0204, 0x0207, 0x020A];

    /// <summary>钩子回调委托，必须保持引用以免被回收。</summary>
    private readonly HookProc _proc;

    /// <summary>钩子线程。</summary>
    private readonly Thread? _thread;

    /// <summary>暂停截止时刻（Stopwatch 刻度）。</summary>
    private long _pauseUntil;

    /// <summary>钩子线程 ID。</summary>
    private uint _threadId;

    /// <summary>钩子句柄。</summary>
    private nint _hook;

    /// <summary>低级鼠标钩子回调。</summary>
    private delegate nint HookProc(int code, nuint wParam, nint lParam);

    /// <summary>创建并（暂停时长大于 0 时）安装钩子。</summary>
    /// <param name="pauseSeconds">最后一次物理操作后的暂停时长。</param>
    /// <param name="logger">日志。</param>
    public UserMouseGuard(double pauseSeconds, ILogger<UserMouseGuard> logger)
    {
        PauseSeconds = Math.Max(0, pauseSeconds);
        _proc = Callback;
        if (PauseSeconds <= 0)
        {
            return;
        }

        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { Name = "lumine-user-mouse-guard", IsBackground = true };
        _thread.Start();
        ready.Wait(TimeSpan.FromSeconds(1));
        if (_hook == 0)
        {
            logger.LogWarning("Could not install the user mouse hook; user takeover will not pause input.");
        }
    }

    /// <inheritdoc />
    public double PauseSeconds { get; }

    /// <inheritdoc />
    public bool IsPaused => PauseSeconds > 0 && Stopwatch.GetTimestamp() < Interlocked.Read(ref _pauseUntil);

    /// <summary>剩余暂停时长（秒）。</summary>
    public double Remaining => PauseSeconds <= 0
        ? 0
        : Math.Max(0, (Interlocked.Read(ref _pauseUntil) - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency);

    /// <summary>记录一次人手操作，把暂停延长到此刻之后 <see cref="PauseSeconds"/> 秒。</summary>
    public void Trigger()
    {
        if (PauseSeconds <= 0)
        {
            return;
        }

        var deadline = Stopwatch.GetTimestamp() + (long)(PauseSeconds * Stopwatch.Frequency);
        var current = Interlocked.Read(ref _pauseUntil);
        while (deadline > current)
        {
            var observed = Interlocked.CompareExchange(ref _pauseUntil, deadline, current);
            if (observed == current)
            {
                break;
            }

            current = observed;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_thread is null)
        {
            return;
        }

        if (_threadId != 0)
        {
            User32.PostThreadMessage(_threadId, WmQuit, 0, 0);
        }

        _thread.Join(TimeSpan.FromSeconds(1));
    }

    /// <summary>钩子线程：创建消息队列、安装钩子并运行消息循环，退出时卸载。</summary>
    private void Run(ManualResetEventSlim ready)
    {
        _threadId = Kernel32.GetCurrentThreadId();
        // 先创建消息队列，保证 PostThreadMessage(WM_QUIT) 不会丢失。
        User32.PeekMessage(out _, 0, 0, 0, 0);
        _hook = User32.SetWindowsHookEx(WhMouseLowLevel, Marshal.GetFunctionPointerForDelegate(_proc),
            Kernel32.GetModuleHandle(null), 0);
        ready.Set();
        if (_hook == 0)
        {
            return;
        }

        try
        {
            while (User32.GetMessage(out _, 0, 0, 0) > 0)
            {
                // 只需要驱动钩子回调，不分发窗口消息。
            }
        }
        finally
        {
            User32.UnhookWindowsHookEx(_hook);
            _hook = 0;
        }
    }

    /// <summary>钩子回调：未带注入标志的移动、按键、滚轮视为人手操作。必须尽快返回。</summary>
    private unsafe nint Callback(int code, nuint wParam, nint lParam)
    {
        if (code >= 0 && lParam != 0 && TrackedMessages.Contains((uint)wParam))
        {
            var data = (MouseHookData*)lParam;
            if ((data->Flags & InjectedFlags) == 0)
            {
                Trigger();
            }
        }

        return User32.CallNextHookEx(_hook, code, wParam, lParam);
    }
}
