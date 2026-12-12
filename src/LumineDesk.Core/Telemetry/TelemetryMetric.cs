namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 全链路各阶段的耗时（毫秒），按链路顺序排列。
/// </summary>
public enum TelemetryMetric
{
    /// <summary>从截图回调或轮询开始到发布的总耗时（capture_before_publish_ms）。</summary>
    CaptureBeforePublish,

    /// <summary>CPU 提交 GPU 拷贝调用的耗时，不代表 GPU 执行时间（capture_gpu_copy_submit_ms）。</summary>
    CaptureGpuCopySubmit,

    /// <summary>同步 Map 调用耗时，包含等待 GPU（capture_map_wait_ms）。</summary>
    CaptureMapWait,

    /// <summary>像素复制到池化帧缓冲的耗时（capture_cpu_copy_ms）。</summary>
    CaptureCpuCopy,

    /// <summary>取帧时从合成器渲染起算的源帧龄，仅 WGC 提供（observation_source_age_ms）。</summary>
    ObservationSourceAge,

    /// <summary>取帧时画面的帧龄（observation_age_ms）。</summary>
    ObservationAge,

    /// <summary>缩放与颜色转换（frame_resize_ms）。</summary>
    FrameResize,

    /// <summary>JPEG 编码（frame_encode_ms）。</summary>
    FrameEncode,

    /// <summary>请求体序列化（request_json_encode_ms）。</summary>
    RequestEncode,

    /// <summary>网络与排队：一次请求的往返时间减去服务端处理时间。</summary>
    Network,

    /// <summary>服务端处理总时长（X-Evaluation-Timing.server_total_ms）。</summary>
    ServerTotal,

    /// <summary>服务端报告的模型耗时（_latency_ms）。</summary>
    ModelLatency,

    /// <summary>GPU 墙钟时间（_gpu_wall_ms）。</summary>
    GpuWall,

    /// <summary>响应解析（response_json_decode_ms）。</summary>
    ResponseDecode,

    /// <summary>推理往返（inference_latency_ms）。</summary>
    Inference,

    /// <summary>收到回复到开始执行动作的等待（等上一批动作执行完）。</summary>
    QueueWait,

    /// <summary>6 个切片的实际执行时长（action_slices_duration_ms）。</summary>
    ActionSlices,

    /// <summary>切片执行超出目标时长的部分（action_overrun_ms）。</summary>
    ActionOverrun,

    /// <summary>端到端：画面采集到对应动作开始执行。</summary>
    EndToEnd,

    /// <summary>单个切片实际耗时与目标 33.3 ms 的偏差（正数为超时）。</summary>
    SliceDeviation,
}
