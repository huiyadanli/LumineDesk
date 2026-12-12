namespace LumineDesk.Platform.Windows.Simulation;

/// <summary>
/// 模拟游戏的视角：由 <see cref="SimulatedInput"/> 的相对移动累加，<see cref="SimulatedCaptureSource"/> 据此生成画面，
/// 让动作交接的画面反馈也能看到变化。动作线程写、截图线程读，用原子操作。
/// </summary>
public sealed class SimulatedCamera
{
    /// <summary>水平累计位移（像素）。</summary>
    private long _yaw;

    /// <summary>垂直累计位移（像素）。</summary>
    private long _pitch;

    /// <summary>水平累计位移。</summary>
    public long Yaw => Interlocked.Read(ref _yaw);

    /// <summary>垂直累计位移。</summary>
    public long Pitch => Interlocked.Read(ref _pitch);

    /// <summary>累加一次相对移动。</summary>
    public void Move(int dx, int dy)
    {
        Interlocked.Add(ref _yaw, dx);
        Interlocked.Add(ref _pitch, dy);
    }
}
