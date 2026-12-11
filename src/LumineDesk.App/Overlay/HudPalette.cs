using System.Windows.Media;
using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Overlay;

/// <summary>遮罩的颜色（设计 6.6）：深色半透明底上的三级文字和语义色。全部冻结，可跨线程共享。</summary>
public static class HudPalette
{
    /// <summary>主文字。</summary>
    public static readonly Brush Text = Create("#F2F5F8");

    /// <summary>辅助文字（45%）。</summary>
    public static readonly Brush Muted = Create("#73F2F5F8");

    /// <summary>正常（绿）。</summary>
    public static readonly Brush Good = Create("#4ADE80");

    /// <summary>注意（琥珀）。</summary>
    public static readonly Brush Warning = Create("#FBBF24");

    /// <summary>严重（红）。</summary>
    public static readonly Brush Critical = Create("#F87171");

    /// <summary>思考与上下文（青）。</summary>
    public static readonly Brush Think = Create("#5BD1FF");

    /// <summary>分段条：帧龄。</summary>
    public static readonly Brush StageAge = Create("#94A3B8");

    /// <summary>分段条：编码。</summary>
    public static readonly Brush StageEncode = Create("#A78BFA");

    /// <summary>按色调取颜色；中性为辅助文字色。</summary>
    public static Brush Of(StatusTone tone) => tone switch
    {
        StatusTone.Good => Good,
        StatusTone.Warning => Warning,
        StatusTone.Critical => Critical,
        _ => Muted,
    };

    /// <summary>创建冻结的画刷。</summary>
    private static Brush Create(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
