namespace LumineDesk.Core.Application;

/// <summary>
/// 运行的结束方式。
/// </summary>
public enum SessionEnd
{
    /// <summary>达到最大步数。</summary>
    Completed,

    /// <summary>操作者停止。</summary>
    Stopped,

    /// <summary>出现错误。</summary>
    Failed,
}

/// <summary>
/// 一次运行的结果。
/// </summary>
/// <param name="End">结束方式。</param>
/// <param name="Error">失败原因。</param>
/// <param name="LogPath">执行日志路径，日志尚未创建时为 null。</param>
public sealed record SessionOutcome(SessionEnd End, Exception? Error, string? LogPath)
{
    /// <summary>失败类别；没有失败时为 <see cref="SessionFailureKind.None"/>。</summary>
    public SessionFailureKind FailureKind =>
        End == SessionEnd.Failed ? Classify(Error) : SessionFailureKind.None;

    /// <summary>出错但没有异常对象时也算未知错误。</summary>
    private static SessionFailureKind Classify(Exception? error) =>
        error is null ? SessionFailureKind.Unknown : SessionFailureClassifier.Classify(error);
}
