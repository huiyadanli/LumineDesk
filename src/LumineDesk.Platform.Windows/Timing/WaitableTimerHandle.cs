using System.ComponentModel;
using System.Runtime.InteropServices;
using LumineDesk.Platform.Windows.Native;
using Microsoft.Win32.SafeHandles;

namespace LumineDesk.Platform.Windows.Timing;

/// <summary>
/// 高精度可等待计时器（CREATE_WAITABLE_TIMER_HIGH_RESOLUTION），可与其他 WaitHandle 一起等待。
/// </summary>
internal sealed class WaitableTimerHandle : WaitHandle
{
    /// <summary>创建计时器。</summary>
    /// <exception cref="Win32Exception">系统不支持高精度计时器（Windows 10 1803 之前）。</exception>
    public WaitableTimerHandle()
    {
        var handle = Kernel32.CreateWaitableTimerEx(0, 0, Kernel32.CreateWaitableTimerHighResolution, Kernel32.TimerAccess);
        if (handle == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: true);
    }

    /// <summary>设置一次性的相对到期时间。</summary>
    public void Arm(double seconds)
    {
        // 负数表示相对时间，单位 100 ns。
        var due = -Math.Max(1L, (long)Math.Ceiling(seconds * 10_000_000));
        if (!Kernel32.SetWaitableTimer(SafeWaitHandle.DangerousGetHandle(), due, 0, 0, 0, false))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }
}
