namespace LumineDesk.Core.Ports;

/// <summary>
/// 高精度等待（Platform 实现，原版 <c>ActionTimer</c>），只在动作线程上使用。
/// </summary>
public interface IPreciseWaiter : IDisposable
{
    /// <summary>
    /// 等待指定秒数，期间可被停止信号打断。
    /// </summary>
    /// <returns>是否因停止而返回。</returns>
    bool Wait(double seconds, CancellationToken stop);
}
