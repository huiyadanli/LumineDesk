namespace LumineDesk.Platform.Windows.Capture;

/// <summary>GPU 纹理回读的 CPU 侧分阶段耗时，均为毫秒。</summary>
/// <param name="GpuCopySubmitMs">提交 GPU 拷贝调用的耗时，不代表 GPU 执行时间。</param>
/// <param name="MapWaitMs">同步 Map 调用耗时，包含等待 GPU。</param>
/// <param name="CpuCopyMs">映射像素复制到帧缓冲的耗时。</param>
internal readonly record struct FrameReadbackTiming(double GpuCopySubmitMs, double MapWaitMs, double CpuCopyMs);
