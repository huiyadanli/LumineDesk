using System.Windows;
using System.Windows.Controls;

namespace LumineDesk.App.Overlay;

/// <summary>
/// 纵向排列子元素，只显示能完整放下的前几个，其余整条隐藏（不显示被截掉一半的行）。
/// 遮罩尺寸固定，空间不够时先省略较早的思考。
/// </summary>
public sealed class FitStackPanel : Panel
{
    /// <summary>创建面板；超出范围的子元素被裁掉。</summary>
    public FitStackPanel()
    {
        ClipToBounds = true;
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var used = 0.0;
        var width = 0.0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            if (used + child.DesiredSize.Height > availableSize.Height)
            {
                break;
            }

            used += child.DesiredSize.Height;
            width = Math.Max(width, child.DesiredSize.Width);
        }

        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, used);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = 0.0;
        var fits = true;
        foreach (UIElement child in InternalChildren)
        {
            var height = child.DesiredSize.Height;
            fits = fits && y + height <= finalSize.Height + 0.5;

            // 放不下的子元素排到可见区域之外，由 ClipToBounds 裁掉。
            child.Arrange(fits ? new Rect(0, y, finalSize.Width, height) : new Rect(0, finalSize.Height + 1, finalSize.Width, height));
            if (fits)
            {
                y += height;
            }
        }

        return finalSize;
    }
}
