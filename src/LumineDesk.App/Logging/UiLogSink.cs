using System.Globalization;
using Serilog.Core;
using Serilog.Events;

namespace LumineDesk.App.Logging;

/// <summary>
/// 把 Serilog 事件写入 <see cref="UiLogBuffer"/>。
/// </summary>
/// <param name="buffer">界面日志缓冲。</param>
public sealed class UiLogSink(UiLogBuffer buffer) : ILogEventSink
{
    /// <inheritdoc />
    public void Emit(LogEvent logEvent)
    {
        var message = logEvent.RenderMessage(CultureInfo.InvariantCulture);
        if (logEvent.Exception is { } exception)
        {
            message += $" ({exception.GetType().Name}: {exception.Message})";
        }

        buffer.Add(logEvent.Timestamp.LocalDateTime, Abbreviate(logEvent.Level), message);
    }

    /// <summary>级别缩写，与文件日志一致。</summary>
    private static string Abbreviate(LogEventLevel level) => level switch
    {
        LogEventLevel.Verbose => "VRB",
        LogEventLevel.Debug => "DBG",
        LogEventLevel.Information => "INF",
        LogEventLevel.Warning => "WRN",
        LogEventLevel.Error => "ERR",
        _ => "FTL",
    };
}
