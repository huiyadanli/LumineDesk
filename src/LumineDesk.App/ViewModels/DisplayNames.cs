using LumineDesk.App.Localization;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 枚举的显示名与下拉选项。译文键为 “分组.枚举名”，例如 <c>state.Running</c>、<c>captureMode.Wgc</c>。
/// </summary>
public static class DisplayNames
{
    /// <summary>运行状态。</summary>
    public static string Of(Translator translator, AgentState state) => translator.Get($"state.{state}");

    /// <summary>耗时阶段。</summary>
    public static string Of(Translator translator, TelemetryMetric metric) => translator.Get($"metric.{metric}");

    /// <summary>服务端模式。</summary>
    public static string Of(Translator translator, ModelMode mode) => translator.Get($"modelMode.{mode}");

    /// <summary>
    /// 截图方式。WGC HDR 不在界面上提供（Core 和 Platform 仍保留实现）；设置中残留的 WGC HDR 由 “开始” 页改回 WGC。
    /// </summary>
    public static IReadOnlyList<Option<CaptureMode>> CaptureModes(Translator translator) =>
        Options(translator, "captureMode", CaptureMode.Wgc, CaptureMode.BitBlt, CaptureMode.DwmSharedSurface);

    /// <summary>人手接管。</summary>
    public static IReadOnlyList<Option<UserTakeoverMode>> TakeoverModes(Translator translator) =>
        Options(translator, "takeoverMode", UserTakeoverMode.PauseThenResume, UserTakeoverMode.Ignore);

    /// <summary>动作交接。</summary>
    public static IReadOnlyList<Option<ContinuityMode>> ContinuityModes(Translator translator) =>
        Options(translator, "continuityMode", ContinuityMode.Default, ContinuityMode.Adaptive);

    /// <summary>遮罩显示档位。</summary>
    public static IReadOnlyList<Option<OverlayMode>> OverlayModes(Translator translator) =>
        Options(translator, "overlayMode", OverlayMode.Hidden, OverlayMode.Compact, OverlayMode.Detailed);

    /// <summary>遮罩停靠位置。</summary>
    public static IReadOnlyList<Option<OverlayDock>> OverlayDocks(Translator translator) =>
        Options(translator, "overlayDock", OverlayDock.BottomLeft, OverlayDock.TopLeft, OverlayDock.TopRight,
            OverlayDock.BottomRight, OverlayDock.OutsideRight);

    /// <summary>提示词预览的模式。</summary>
    public static IReadOnlyList<Option<ModelMode>> ModelModes(Translator translator) =>
        Options(translator, "modelMode", ModelMode.Reasoning, ModelMode.Instant);

    /// <summary>界面语言：第一项 “跟随系统”（取值为空字符串），其余用语言自身的名称显示。</summary>
    public static IReadOnlyList<Option<string>> Languages(Translator translator) =>
    [
        new(string.Empty, "settings.language.system", translator),
        .. translator.Languages.Select(pack => new Option<string>(pack.Code, pack.Name)),
    ];

    /// <summary>按 “分组.枚举名” 生成选项。</summary>
    private static Option<T>[] Options<T>(Translator translator, string group, params T[] values) where T : struct, Enum =>
        values.Select(value => new Option<T>(value, $"{group}.{value}", translator)).ToArray();
}
