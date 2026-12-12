using System.Globalization;
using System.Text.Json.Nodes;
using LumineDesk.Core.Agent;

namespace LumineDesk.Infrastructure.Logging;

/// <summary>
/// 把步骤记录整理为 JSONL 行（原版 <c>format_record</c>）：去掉单调时间字段，补充步号和时区，
/// 为每个 *_at_unix 字段生成本地时间字符串（带 UTC 偏移）。
/// </summary>
public static class RecordFormatter
{
    /// <summary>
    /// 原地整理记录。记录提交后归写入线程所有，可以直接修改。
    /// </summary>
    /// <param name="record">步骤记录。</param>
    /// <param name="step">步号。</param>
    /// <param name="actionObservationIndex">执行过动作时为观察序号，否则为 null。</param>
    public static JsonObject Format(JsonObject record, int step, int? actionObservationIndex)
    {
        foreach (var key in record.Select(pair => pair.Key).Where(key => key.EndsWith("_monotonic", StringComparison.Ordinal)).ToList())
        {
            record.Remove(key);
        }

        record["step"] = step;
        record["executed_action_observation_index"] = actionObservationIndex;
        record["log_timezone"] = DateTimeOffset.Now.ToString("zzz", CultureInfo.InvariantCulture);

        foreach (var key in record.Select(pair => pair.Key).Where(key => key.EndsWith("_at_unix", StringComparison.Ordinal)).ToList())
        {
            record[key[..^5]] = WallTime(record.GetDouble(key));
        }

        var timestamp = record.GetDouble("response_received_at_unix")
                        ?? record.GetDouble("inference_finished_at_unix")
                        ?? record.GetDouble("event_finished_at_unix")
                        ?? record.GetDouble("timestamp");
        record["timestamp"] = timestamp;
        record["wall_time"] = WallTime(timestamp);
        return record;
    }

    /// <summary>
    /// Unix 时间转为本地时间字符串，精确到毫秒并带 UTC 偏移，如 2026-12-07T18:20:01.123+08:00。
    /// </summary>
    public static string? WallTime(double? timestamp)
    {
        if (timestamp is not { } value || !double.IsFinite(value))
        {
            return null;
        }

        var time = DateTimeOffset.UnixEpoch.AddTicks((long)(value * TimeSpan.TicksPerSecond)).ToLocalTime();
        return time.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture);
    }
}
