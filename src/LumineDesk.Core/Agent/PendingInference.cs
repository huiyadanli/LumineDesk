namespace LumineDesk.Core.Agent;

/// <summary>
/// 一个已提交的推理（原版的 pending future）。
/// </summary>
public sealed class PendingInference
{
    /// <summary>是否已开始执行；未开始就被停止时，不借用上一个请求的耗时记录。</summary>
    private volatile bool _started;

    /// <summary>创建并启动推理。</summary>
    /// <param name="index">观察序号。</param>
    /// <param name="run">推理过程。</param>
    public PendingInference(int index, Func<Task<InferenceResult>> run)
    {
        Index = index;
        Task = System.Threading.Tasks.Task.Run(() =>
        {
            _started = true;
            return run();
        });
    }

    /// <summary>观察序号。</summary>
    public int Index { get; }

    /// <summary>推理任务。推理内部捕获所有错误并写入记录，只有停止会让任务以异常结束。</summary>
    public Task<InferenceResult> Task { get; }

    /// <summary>是否已开始执行。</summary>
    public bool Started => _started;

    /// <summary>最多等待指定秒数，任务完成时立即返回，不抛出任务的异常。</summary>
    public void WaitFor(double seconds)
    {
        if (!Task.IsCompleted)
        {
            ((IAsyncResult)Task).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Max(0, seconds)));
        }
    }
}
