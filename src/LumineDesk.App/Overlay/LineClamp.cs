using System.Windows;
using System.Windows.Controls;

namespace LumineDesk.App.Overlay;

/// <summary>
/// 按整行截断其中的 <see cref="TextBlock"/>：高度取“最多 <see cref="MaxLines"/> 行”与“可用高度能放下的整行数”中较小的一个，
/// 最后一行以 TextBlock 自身的省略号结尾，不出现被裁掉一半的行。
/// 遮罩尺寸固定，思考文本很长（真实思考常有一两百字）时，最新思考先占满剩余空间，再截断。
/// 子元素必须是设置了 <see cref="TextBlock.LineHeight"/> 且使用 <c>BlockLineHeight</c> 的 TextBlock。
/// </summary>
public sealed class LineClamp : Decorator
{
    /// <summary>最多显示的行数。</summary>
    public static readonly DependencyProperty MaxLinesProperty = DependencyProperty.Register(nameof(MaxLines), typeof(int),
        typeof(LineClamp), new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>最多显示的行数。</summary>
    public int MaxLines
    {
        get => (int)GetValue(MaxLinesProperty);
        set => SetValue(MaxLinesProperty, value);
    }

    /// <summary>可显示的行数，由上一次测量确定（测试和调试用）。</summary>
    public int VisibleLines { get; private set; }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is not TextBlock text || !(text.LineHeight > 0))
        {
            return base.MeasureOverride(constraint);
        }

        // 1. 可用高度能放下的整行数，再受 MaxLines 限制；+0.5 容忍布局舍入。
        var lines = Math.Max(0, MaxLines);
        if (!double.IsInfinity(constraint.Height))
        {
            lines = Math.Min(lines, (int)Math.Floor((constraint.Height + 0.5) / text.LineHeight));
        }

        // 2. 用 MaxHeight 让 TextBlock 在最后一行显示省略号；只在变化时设置，避免反复失效布局。
        VisibleLines = lines;
        var maxHeight = lines * text.LineHeight;
        if (!text.MaxHeight.Equals(maxHeight))
        {
            text.MaxHeight = maxHeight;
        }

        text.Measure(constraint);
        return text.DesiredSize;
    }
}
