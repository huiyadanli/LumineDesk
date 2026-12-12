namespace LumineDesk.Core.Ports;

/// <summary>
/// 人手接管信号（Platform 实现，原版 <c>UserMouseGuard</c>）。
/// </summary>
public interface IUserTakeoverSignal
{
    /// <summary>当前是否处于接管暂停中。</summary>
    bool IsPaused { get; }

    /// <summary>空闲多久后恢复（秒），0 表示未启用。</summary>
    double PauseSeconds { get; }
}
