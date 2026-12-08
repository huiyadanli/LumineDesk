using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>枚举的中文显示名。</summary>
public static class DisplayNames
{
    /// <summary>运行状态。</summary>
    public static string Of(AgentState state) => state switch
    {
        AgentState.Starting => "准备中",
        AgentState.Running => "运行中",
        AgentState.UserTakeover => "暂停：用户接管",
        AgentState.Refocusing => "正在切回游戏",
        AgentState.FocusLost => "暂停：游戏失焦",
        AgentState.RetryBackoff => "重试退避",
        AgentState.ContextReset => "重置上下文",
        AgentState.Stopped => "已停止",
        AgentState.Failed => "出错",
        _ => state.ToString(),
    };

    /// <summary>耗时阶段。</summary>
    public static string Of(TelemetryMetric metric) => metric switch
    {
        TelemetryMetric.ObservationAge => "截图帧龄",
        TelemetryMetric.FrameResize => "缩放",
        TelemetryMetric.FrameEncode => "JPEG 编码",
        TelemetryMetric.RequestEncode => "请求序列化",
        TelemetryMetric.Network => "网络与排队",
        TelemetryMetric.ServerTotal => "服务端总计",
        TelemetryMetric.ModelLatency => "模型耗时",
        TelemetryMetric.GpuWall => "GPU",
        TelemetryMetric.ResponseDecode => "响应解析",
        TelemetryMetric.Inference => "推理往返",
        TelemetryMetric.QueueWait => "等待执行",
        TelemetryMetric.ActionSlices => "动作执行",
        TelemetryMetric.ActionOverrun => "动作超时",
        TelemetryMetric.EndToEnd => "端到端",
        TelemetryMetric.SliceDeviation => "切片偏差",
        _ => metric.ToString(),
    };

    /// <summary>服务端模式。</summary>
    public static string Of(ModelMode mode) => mode == ModelMode.Reasoning ? "Adaptive Thinking" : "Instant";

    /// <summary>截图方式。</summary>
    public static IReadOnlyList<Option<CaptureMode>> CaptureModes { get; } =
    [
        new(CaptureMode.Wgc, "WGC（推荐）"),
        new(CaptureMode.WgcHdr, "WGC HDR"),
        new(CaptureMode.BitBlt, "BitBlt"),
        new(CaptureMode.DwmSharedSurface, "DWM 共享表面"),
    ];

    /// <summary>人手接管。</summary>
    public static IReadOnlyList<Option<UserTakeoverMode>> TakeoverModes { get; } =
    [
        new(UserTakeoverMode.PauseThenResume, "暂停，空闲 750 ms 后恢复"),
        new(UserTakeoverMode.Ignore, "不影响模拟操作"),
    ];

    /// <summary>动作交接。</summary>
    public static IReadOnlyList<Option<ContinuityMode>> ContinuityModes { get; } =
    [
        new(ContinuityMode.Default, "默认（批次结束松开移动键）"),
        new(ContinuityMode.Adaptive, "自适应（按画面反馈延长）"),
    ];

    /// <summary>遮罩显示档位。</summary>
    public static IReadOnlyList<Option<OverlayMode>> OverlayModes { get; } =
    [
        new(OverlayMode.Hidden, "隐藏"),
        new(OverlayMode.Compact, "简洁"),
        new(OverlayMode.Detailed, "详细"),
    ];

    /// <summary>遮罩停靠位置。</summary>
    public static IReadOnlyList<Option<OverlayDock>> OverlayDocks { get; } =
    [
        new(OverlayDock.TopRight, "客户区右上角"),
        new(OverlayDock.TopLeft, "客户区左上角"),
        new(OverlayDock.BottomRight, "客户区右下角"),
        new(OverlayDock.BottomLeft, "客户区左下角"),
        new(OverlayDock.OutsideRight, "窗口外右侧"),
    ];

    /// <summary>提示词预览的模式。</summary>
    public static IReadOnlyList<Option<ModelMode>> ModelModes { get; } =
    [
        new(ModelMode.Reasoning, "Adaptive Thinking"),
        new(ModelMode.Instant, "Instant"),
    ];
}
