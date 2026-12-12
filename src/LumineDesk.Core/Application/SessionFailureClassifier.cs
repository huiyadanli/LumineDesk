using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Application;

/// <summary>
/// 把会话或连接检查的异常归入 <see cref="SessionFailureKind"/>。只看异常类型和结构化字段，不解析消息文本。
/// </summary>
public static class SessionFailureClassifier
{
    /// <summary>归类一个异常；为 null 时返回 <see cref="SessionFailureKind.None"/>。</summary>
    /// <param name="error">异常。</param>
    public static SessionFailureKind Classify(Exception? error) => error switch
    {
        null => SessionFailureKind.None,
        SessionFailureException failure => failure.Kind,
        ModelServerException server => Classify(server.HttpStatus, server.ErrorType),
        AggregateException { InnerExceptions.Count: 1 } aggregate => Classify(aggregate.InnerExceptions[0]),
        _ => SessionFailureKind.Unknown,
    };

    /// <summary>
    /// 按 HTTP 状态码和错误类型归类模型服务的错误：401/403 拒绝访问；409 被占用；
    /// 其他 4xx 或协议校验失败（RuntimeError）视为不兼容；5xx 为服务错误；没有状态码的是连不上。
    /// </summary>
    /// <param name="httpStatus">HTTP 状态码，没有时为 null。</param>
    /// <param name="errorType">错误类型名（原版 <c>error_type</c>）。</param>
    public static SessionFailureKind Classify(int? httpStatus, string? errorType) => httpStatus switch
    {
        401 or 403 => SessionFailureKind.ServerUnauthorized,
        409 => SessionFailureKind.ServerBusy,
        >= 500 => SessionFailureKind.ServerError,
        not null => SessionFailureKind.ServerIncompatible,
        null when errorType is "RuntimeError" or "JSONDecodeError" or "JsonException" => SessionFailureKind.ServerIncompatible,
        null => SessionFailureKind.ServerUnreachable,
    };
}
