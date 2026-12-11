using System.Windows;
using System.Windows.Media;
using LumineDesk.App.ViewModels;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.Overlay;

/// <summary>
/// 近几十步端到端延迟的迷你柱状图：每根柱按 200 ms 预算着色，虚线为预算线。自绘，不生成子元素。
/// </summary>
public sealed class LatencyBars : FrameworkElement
{
    /// <summary>延迟序列（毫秒，从旧到新）。</summary>
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values),
        typeof(IReadOnlyList<double>), typeof(LatencyBars),
        new FrameworkPropertyMetadata(Array.Empty<double>(), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>预算线的画笔（琥珀色虚线）。</summary>
    private static readonly Pen BudgetPen = CreateBudgetPen();

    /// <summary>纵轴上限至少为预算的倍数，避免小波动被放大。</summary>
    private const double MinScaleFactor = 2.25;

    /// <summary>延迟序列。</summary>
    public IReadOnlyList<double> Values
    {
        get => (IReadOnlyList<double>)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawing)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var values = Values;
        var budget = TelemetryHub.BatchBudgetMs;
        var scale = Math.Max(budget * MinScaleFactor, values.Count == 0 ? 0 : values.Max());
        const double gap = 1;
        const int slots = 60;
        var barWidth = Math.Max(1, (width - gap * (slots - 1)) / slots);
        var start = width - values.Count * (barWidth + gap) + gap;
        for (var index = 0; index < values.Count; index++)
        {
            var value = values[index];
            var barHeight = Math.Max(2, Math.Min(1, value / scale) * height);
            var x = start + index * (barWidth + gap);
            drawing.DrawRectangle(HudPalette.Of(SnapshotText.LatencyTone(value)), null,
                new Rect(x, height - barHeight, barWidth, barHeight));
        }

        var y = Math.Round(height - budget / scale * height) + 0.5;
        drawing.DrawLine(BudgetPen, new Point(0, y), new Point(width, y));
    }

    /// <summary>创建预算线画笔。</summary>
    private static Pen CreateBudgetPen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x8C, 0xFB, 0xBF, 0x24)), 1) { DashStyle = new DashStyle([3, 3], 0) };
        pen.Freeze();
        return pen;
    }
}
