namespace LumineDesk.Core.Ports;

/// <summary>
/// 一帧截图的不可变计时。子阶段包含在发布前总耗时中；原有采集时刻仍指发布时刻。
/// </summary>
/// <param name="StartedAt">截图回调或轮询开始的会话单调时间（秒）。</param>
/// <param name="SourceFrameAt">源画面渲染的会话单调时间（秒）；只有 WGC 提供，其他方式为 null。</param>
/// <param name="GpuCopySubmitMs">CPU 提交 GPU 拷贝调用的耗时，不是 GPU 执行时间；非 GPU 截图为 null。</param>
/// <param name="MapWaitMs">同步 Map 调用耗时，包含等待 GPU 的时间；非 GPU 截图为 null。</param>
/// <param name="CpuCopyMs">把像素复制到池化帧缓冲的耗时（毫秒）。</param>
/// <param name="BeforePublishMs">从开始到发布的总耗时（毫秒），由发布方补充。</param>
public readonly record struct FrameCaptureTiming(double StartedAt, double? SourceFrameAt,
    double? GpuCopySubmitMs, double? MapWaitMs, double CpuCopyMs, double BeforePublishMs = 0);
