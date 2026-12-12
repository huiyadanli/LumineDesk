namespace LumineDesk.Core.Agent;

/// <summary>
/// 一次运行共享的停止信号（原版 <c>stop_event</c>）。热键、界面和运行循环都可以触发；
/// 触发后所有等待立即返回，热路径抛出 <see cref="OperationCanceledException"/>（相当于原版的 KeyboardInterrupt）。
/// </summary>
public sealed class StopSignal : IDisposable
{
    /// <summary>底层的取消源。</summary>
    private readonly CancellationTokenSource _source = new();

    /// <summary>取消令牌，用于取消 HTTP 请求等异步操作。</summary>
    public CancellationToken Token => _source.Token;

    /// <summary>是否已触发。</summary>
    public bool IsSet => _source.IsCancellationRequested;

    /// <summary>触发停止，可重复调用。</summary>
    public void Set()
    {
        try
        {
            _source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 运行已结束，忽略。
        }
    }

    /// <summary>已触发时抛出 <see cref="OperationCanceledException"/>。</summary>
    public void ThrowIfSet()
    {
        if (IsSet)
        {
            throw new OperationCanceledException("Stopped by operator", Token);
        }
    }

    /// <summary>
    /// 等待指定秒数，期间可被停止打断。
    /// </summary>
    /// <returns>是否已触发停止。</returns>
    public bool Wait(double seconds)
    {
        if (IsSet)
        {
            return true;
        }

        if (seconds <= 0)
        {
            return false;
        }

        return Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(seconds));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _source.Dispose();
    }
}
