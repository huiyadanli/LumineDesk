using System.Text.Json;
using System.Text.Json.Nodes;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 错误分类结果（原版 <c>error_details</c>），区分可重试的传输错误和永久性错误。
/// </summary>
/// <param name="ErrorType">错误类型名。</param>
/// <param name="HttpStatus">HTTP 状态码。</param>
/// <param name="Retryable">是否可以重试。</param>
public sealed record ErrorDetails(string ErrorType, int? HttpStatus, bool Retryable)
{
    /// <summary>
    /// 对异常分类。模型服务异常使用实现方给出的分类；超时、IO 和 JSON 错误可重试；
    /// parse 阶段的协议错误可重试；其他错误不可重试。
    /// </summary>
    /// <param name="exception">异常。</param>
    /// <param name="phase">出错阶段：preprocess / request / history / parse。</param>
    public static ErrorDetails Classify(Exception exception, string phase)
    {
        if (exception is ModelServerException server)
        {
            return new ErrorDetails(server.ErrorType, server.HttpStatus, server.Retryable);
        }

        var chain = new List<Exception>();
        for (var current = exception; current is not null && !chain.Contains(current); current = current.InnerException)
        {
            chain.Add(current);
        }

        var retryable = chain.Any(item => item is TimeoutException or IOException or JsonException);
        if (phase == "parse" && exception is ActionParseException)
        {
            retryable = true;
        }

        return new ErrorDetails(chain[^1].GetType().Name, null, retryable);
    }

    /// <summary>写入记录：error_type、http_status（有值时）、retryable。</summary>
    public void WriteTo(JsonObject record)
    {
        record["error_type"] = ErrorType;
        if (HttpStatus is { } status)
        {
            record["http_status"] = status;
        }

        record["retryable"] = Retryable;
    }
}
