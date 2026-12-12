using System.Text.Json.Nodes;
using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 一次观察的元数据（原版 <c>_read_observation</c> 返回的 metadata）。
/// </summary>
/// <param name="CapturedAtUnix">采集时刻（Unix 时间）。</param>
/// <param name="FrameId">帧序号。</param>
/// <param name="AgeMs">取帧时的帧龄（毫秒）。</param>
/// <param name="CaptureTiming">该帧的截图阶段计时；未提供时为 null。</param>
/// <param name="SourceAgeMs">观察时源画面的帧龄（毫秒）；没有源时间戳时为 null。</param>
public sealed record ObservationMetadata(double CapturedAtUnix, long FrameId, double AgeMs,
    FrameCaptureTiming? CaptureTiming = null, double? SourceAgeMs = null)
{
    /// <summary>转为记录字段。</summary>
    public JsonObject ToJson()
    {
        var record = new JsonObject
        {
            ["observation_captured_at_unix"] = CapturedAtUnix,
            ["observation_frame_id"] = FrameId,
            ["observation_age_ms"] = AgeMs,
        };

        // 扩展字段只描述该帧实际测得的阶段，不为模拟帧或非 GPU 截图伪造零值。
        if (CaptureTiming is { } timing)
        {
            record["capture_before_publish_ms"] = timing.BeforePublishMs;
            record["capture_cpu_copy_ms"] = timing.CpuCopyMs;
            if (timing.GpuCopySubmitMs is { } submit)
            {
                record["capture_gpu_copy_submit_ms"] = submit;
            }

            if (timing.MapWaitMs is { } map)
            {
                record["capture_map_wait_ms"] = map;
            }
        }

        if (SourceAgeMs is { } sourceAge)
        {
            record["observation_source_age_ms"] = sourceAge;
        }

        return record;
    }
}
