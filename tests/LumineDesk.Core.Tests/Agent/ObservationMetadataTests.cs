using LumineDesk.Core.Agent;
using LumineDesk.Core.Ports;

namespace LumineDesk.Core.Tests.Agent;

/// <summary>截图阶段计时写入兼容的观察记录，不为不可用的阶段填充零值。</summary>
public class ObservationMetadataTests
{
    /// <summary>未提供扩展计时的帧只输出原版的三个观察字段。</summary>
    [Fact]
    public void WithoutCaptureTimingKeepsOriginalFields()
    {
        var record = new ObservationMetadata(100, 7, 12).ToJson();
        Assert.Equal(3, record.Count);
        Assert.Equal(100, record.GetDouble("observation_captured_at_unix"));
        Assert.Equal(7, record.GetInt("observation_frame_id"));
        Assert.Equal(12, record.GetDouble("observation_age_ms"));
    }

    /// <summary>GPU 截图的所有子阶段和源帧龄独立写入，原有帧龄不被总耗时替换。</summary>
    [Fact]
    public void SerializesMeasuredStagesAndSourceAge()
    {
        var timing = new FrameCaptureTiming(98, 97, 0.2, 3.5, 0.4, 5);
        var record = new ObservationMetadata(100, 7, 12, timing, 30).ToJson();
        Assert.Equal(12, record.GetDouble("observation_age_ms"));
        Assert.Equal(5, record.GetDouble("capture_before_publish_ms"));
        Assert.Equal(0.2, record.GetDouble("capture_gpu_copy_submit_ms"));
        Assert.Equal(3.5, record.GetDouble("capture_map_wait_ms"));
        Assert.Equal(0.4, record.GetDouble("capture_cpu_copy_ms"));
        Assert.Equal(30, record.GetDouble("observation_source_age_ms"));
    }

    /// <summary>BitBlt 没有 Map 和源时间戳，其日志不应伪造这些阶段。</summary>
    [Fact]
    public void OmitsUnavailableGpuAndSourceMeasurements()
    {
        var timing = new FrameCaptureTiming(98, null, null, null, 0.4, 5);
        var record = new ObservationMetadata(100, 7, 12, timing).ToJson();
        Assert.Equal(5, record.GetDouble("capture_before_publish_ms"));
        Assert.Equal(0.4, record.GetDouble("capture_cpu_copy_ms"));
        Assert.False(record.ContainsKey("capture_gpu_copy_submit_ms"));
        Assert.False(record.ContainsKey("capture_map_wait_ms"));
        Assert.False(record.ContainsKey("observation_source_age_ms"));
    }
}
