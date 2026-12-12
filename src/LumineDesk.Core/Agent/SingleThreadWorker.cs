using System.Collections.Concurrent;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 在一个专用线程上依次执行工作项（取代原版 max_workers=1 的 ThreadPoolExecutor）。
/// 动作执行需要稳定的高精度等待，不能与线程池共享线程。
/// </summary>
public sealed class SingleThreadWorker : IDisposable
{
    /// <summary>待执行的工作项。</summary>
    private readonly BlockingCollection<(Action Work, TaskCompletionSource Completion)> _queue = new();

    /// <summary>工作线程。</summary>
    private readonly Thread _thread;

    /// <summary>创建并启动工作线程。</summary>
    /// <param name="name">线程名。</param>
    /// <param name="priority">线程优先级。</param>
    public SingleThreadWorker(string name, ThreadPriority priority)
    {
        _thread = new Thread(Run) { Name = name, IsBackground = true, Priority = priority };
        _thread.Start();
    }

    /// <summary>提交一个工作项，返回表示其完成的任务。</summary>
    public Task Submit(Action work)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add((work, completion));
        return completion.Task;
    }

    /// <summary>
    /// 不再接受新工作，取消尚未开始的工作项，并等待正在执行的工作项结束（原版 <c>shutdown(wait=True, cancel_futures=True)</c>）。
    /// </summary>
    public void Shutdown()
    {
        _queue.CompleteAdding();
        while (_queue.TryTake(out var pending))
        {
            pending.Completion.TrySetCanceled();
        }

        if (Thread.CurrentThread != _thread)
        {
            _thread.Join();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_queue.IsAddingCompleted)
        {
            Shutdown();
        }

        _queue.Dispose();
    }

    /// <summary>线程主循环。</summary>
    private void Run()
    {
        foreach (var (work, completion) in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
                completion.TrySetResult();
            }
            catch (OperationCanceledException exception)
            {
                completion.TrySetException(exception);
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        }
    }
}
