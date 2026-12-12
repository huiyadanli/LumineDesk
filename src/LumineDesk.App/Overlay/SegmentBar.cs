using System.Windows;
using System.Windows.Media;

namespace LumineDesk.App.Overlay;

/// <summary>
/// 延迟分段条（详细档）：按各阶段耗时比例画出相邻的色段，段间留 1 px 缝。自绘，不生成子元素。
/// </summary>
public sealed class SegmentBar : FrameworkElement
{
    /// <summary>各段。</summary>
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(nameof(Segments),
        typeof(IReadOnlyList<StageSegment>), typeof(SegmentBar),
        new FrameworkPropertyMetadata(Array.Empty<StageSegment>(), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>各段。</summary>
    public IReadOnlyList<StageSegment> Segments
    {
        get => (IReadOnlyList<StageSegment>)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawing)
    {
        var segments = Segments.Where(segment => segment.Value > 0).ToArray();
        var total = segments.Sum(segment => segment.Value);
        var width = ActualWidth;
        var height = ActualHeight;
        if (total <= 0 || width <= 0 || height <= 0)
        {
            return;
        }

        // 圆角裁剪整条，段之间留缝。
        drawing.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), height / 2, height / 2));
        const double gap = 1;
        var usable = width - gap * (segments.Length - 1);
        var x = 0.0;
        foreach (var segment in segments)
        {
            var segmentWidth = Math.Max(1, segment.Value / total * usable);
            drawing.DrawRectangle(segment.Brush, null, new Rect(x, 0, segmentWidth, height));
            x += segmentWidth + gap;
        }

        drawing.Pop();
    }
}
