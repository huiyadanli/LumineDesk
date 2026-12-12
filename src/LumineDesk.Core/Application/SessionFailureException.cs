namespace LumineDesk.Core.Application;

/// <summary>
/// 带失败类别的异常。继承 <see cref="InvalidOperationException"/>，抛出处的消息文本和捕获逻辑与原来相同，只多了类别。
/// </summary>
public sealed class SessionFailureException : InvalidOperationException
{
    /// <summary>创建异常。</summary>
    /// <param name="kind">失败类别。</param>
    /// <param name="message">错误信息（与原版一致的英文原文）。</param>
    /// <param name="inner">内部异常。</param>
    public SessionFailureException(SessionFailureKind kind, string message, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
    }

    /// <summary>失败类别。</summary>
    public SessionFailureKind Kind { get; }
}
