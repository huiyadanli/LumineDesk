using System.Windows.Media;

namespace LumineDesk.App.Overlay;

/// <summary>遮罩当前显示的卡片。</summary>
public enum OverlayCard
{
    /// <summary>不显示（空闲，或结束卡片已淡出）。</summary>
    None,

    /// <summary>启动中的胶囊。</summary>
    Starting,

    /// <summary>运行中的 HUD。</summary>
    Live,

    /// <summary>出错结束的说明卡片（显示 10 秒）。</summary>
    Error,

    /// <summary>正常结束的总结卡片（显示 5 秒）。</summary>
    Summary,
}

/// <summary>较早的一条思考。</summary>
/// <param name="Ago">相对时间，如“12 秒前”。</param>
/// <param name="Text">思考内容（单行显示）。</param>
/// <param name="Opacity">越早越淡。</param>
public sealed record ThoughtLine(string Ago, string Text, double Opacity);

/// <summary>动作的一个 33 ms 切片。</summary>
/// <param name="Keys">按住的键，多个键换行显示；没有按键时为 “—”。</param>
/// <param name="Arrow">本切片鼠标位移的方向箭头，没有位移时为 null。</param>
/// <param name="IsEmpty">是否既没有按键也没有位移。</param>
public sealed record SliceCell(string Keys, string? Arrow, bool IsEmpty);

/// <summary>延迟分段条中的一段（详细档）。</summary>
/// <param name="Label">图例文字，如“网络 31”。</param>
/// <param name="Value">耗时（毫秒），按比例决定宽度。</param>
/// <param name="Brush">颜色。</param>
public sealed record StageSegment(string Label, double Value, Brush Brush);

/// <summary>结束总结中的一项。</summary>
/// <param name="Label">名称。</param>
/// <param name="Value">取值。</param>
/// <param name="Brush">取值的颜色。</param>
public sealed record SummaryTile(string Label, string Value, Brush Brush);
