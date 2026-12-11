using LumineDesk.Core.Application;
using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Tests.Application;

/// <summary>失败类别：按异常类型和模型服务的状态码归类，界面据此给出说明。</summary>
public class SessionFailureClassifierTests
{
    /// <summary>模型服务错误按状态码与错误类型归类。</summary>
    [Theory]
    [InlineData(401, "HTTPError", SessionFailureKind.ServerUnauthorized)]
    [InlineData(403, "HTTPError", SessionFailureKind.ServerUnauthorized)]
    [InlineData(409, "HTTPError", SessionFailureKind.ServerBusy)]
    [InlineData(404, "HTTPError", SessionFailureKind.ServerIncompatible)]
    [InlineData(503, "HTTPError", SessionFailureKind.ServerError)]
    [InlineData(null, "RuntimeError", SessionFailureKind.ServerIncompatible)]
    [InlineData(null, "HttpRequestException", SessionFailureKind.ServerUnreachable)]
    [InlineData(null, "Timeout", SessionFailureKind.ServerUnreachable)]
    public void ClassifiesModelServerErrors(int? status, string errorType, SessionFailureKind expected) =>
        Assert.Equal(expected, SessionFailureClassifier.Classify(new ModelServerException("x", false, errorType, status)));

    /// <summary>带类别的异常直接取类别；其他异常为未知；没有异常为 None。</summary>
    [Fact]
    public void ClassifiesOtherExceptions()
    {
        Assert.Equal(SessionFailureKind.FocusTimeout,
            SessionFailureClassifier.Classify(new SessionFailureException(SessionFailureKind.FocusTimeout, "x")));
        Assert.Equal(SessionFailureKind.Unknown, SessionFailureClassifier.Classify(new InvalidOperationException("x")));
        Assert.Equal(SessionFailureKind.None, SessionFailureClassifier.Classify(null));
        Assert.IsAssignableFrom<InvalidOperationException>(new SessionFailureException(SessionFailureKind.Capture, "x"));
    }

    /// <summary>运行结果：只有失败时才有类别，失败但没有异常时为未知。</summary>
    [Fact]
    public void OutcomeExposesFailureKind()
    {
        Assert.Equal(SessionFailureKind.None, new SessionOutcome(SessionEnd.Stopped, null, null).FailureKind);
        Assert.Equal(SessionFailureKind.Unknown, new SessionOutcome(SessionEnd.Failed, null, null).FailureKind);
        Assert.Equal(SessionFailureKind.WindowInvalid, new SessionOutcome(SessionEnd.Failed,
            new SessionFailureException(SessionFailureKind.WindowInvalid, "size"), null).FailureKind);
    }
}
