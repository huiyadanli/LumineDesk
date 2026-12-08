using System.Text.Json.Nodes;

namespace LumineDesk.Core.Ports;

/// <summary>
/// 模型服务调用失败。错误分类与原版 <c>error_details</c> 相同，由实现方在抛出时确定。
/// </summary>
public sealed class ModelServerException : Exception
{
    /// <summary>创建异常。</summary>
    /// <param name="message">错误信息。</param>
    /// <param name="retryable">是否可以重试。</param>
    /// <param name="errorType">错误类型名，写入日志。</param>
    /// <param name="httpStatus">HTTP 状态码，没有时为 null。</param>
    /// <param name="timing">失败前已记录的传输耗时。</param>
    /// <param name="inner">内部异常。</param>
    public ModelServerException(string message, bool retryable, string errorType, int? httpStatus = null,
        JsonObject? timing = null, Exception? inner = null)
        : base(message, inner)
    {
        Retryable = retryable;
        ErrorType = errorType;
        HttpStatus = httpStatus;
        Timing = timing;
    }

    /// <summary>是否可以重试。</summary>
    public bool Retryable { get; }

    /// <summary>错误类型名。</summary>
    public string ErrorType { get; }

    /// <summary>HTTP 状态码。</summary>
    public int? HttpStatus { get; }

    /// <summary>失败前已记录的传输耗时。</summary>
    public JsonObject? Timing { get; }
}
