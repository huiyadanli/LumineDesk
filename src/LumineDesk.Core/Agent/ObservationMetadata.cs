using System.Text.Json.Nodes;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 一次观察的元数据（原版 <c>_read_observation</c> 返回的 metadata）。
/// </summary>
/// <param name="CapturedAtUnix">采集时刻（Unix 时间）。</param>
/// <param name="FrameId">帧序号。</param>
/// <param name="AgeMs">取帧时的帧龄（毫秒）。</param>
public sealed record ObservationMetadata(double CapturedAtUnix, long FrameId, double AgeMs)
{
    /// <summary>转为记录字段。</summary>
    public JsonObject ToJson() => new()
    {
        ["observation_captured_at_unix"] = CapturedAtUnix,
        ["observation_frame_id"] = FrameId,
        ["observation_age_ms"] = AgeMs,
    };
}
