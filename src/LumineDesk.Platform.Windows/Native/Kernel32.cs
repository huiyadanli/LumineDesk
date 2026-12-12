using System.Runtime.InteropServices;

namespace LumineDesk.Platform.Windows.Native;

/// <summary>kernel32.dll。</summary>
internal static partial class Kernel32
{
    /// <summary>CREATE_WAITABLE_TIMER_HIGH_RESOLUTION。</summary>
    public const uint CreateWaitableTimerHighResolution = 0x2;

    /// <summary>SYNCHRONIZE | TIMER_MODIFY_STATE。</summary>
    public const uint TimerAccess = 0x100002;

    /// <summary>创建可等待计时器。</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true)]
    public static partial nint CreateWaitableTimerEx(nint attributes, nint name, uint flags, uint access);

    /// <summary>设置计时器，dueTime 为负数表示相对时间（100 ns）。</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWaitableTimer(nint timer, in long dueTime, int period, nint completion, nint argument,
        [MarshalAs(UnmanagedType.Bool)] bool resume);

    /// <summary>当前线程 ID。</summary>
    [LibraryImport("kernel32.dll")]
    public static partial uint GetCurrentThreadId();

    /// <summary>模块句柄，传 null 取当前进程的 exe。</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint GetModuleHandle(string? name);
}
