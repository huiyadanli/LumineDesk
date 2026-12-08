namespace LumineDesk.Platform.Windows.Imaging.Scaling;

/// <summary>
/// 非整数倍区域插值的权重表（原版 computeResizeAreaTab 的结果），按（源尺寸, 目标尺寸）缓存。
/// </summary>
internal sealed class WeightedPlan
{
    /// <summary>计算横向、纵向的权重表。</summary>
    public WeightedPlan(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, double scaleX, double scaleY)
    {
        SourceWidth = sourceWidth;
        SourceHeight = sourceHeight;
        TargetWidth = targetWidth;
        TargetHeight = targetHeight;

        var columns = new AreaWeight[sourceWidth * 2];
        Columns = columns.AsSpan(0, AreaWeight.Compute(sourceWidth, targetWidth, scaleX, columns)).ToArray();
        var rows = new AreaWeight[sourceHeight * 2];
        Rows = rows.AsSpan(0, AreaWeight.Compute(sourceHeight, targetHeight, scaleY, rows)).ToArray();

        // 表项按目标列连续排列，记下每个目标列的起点
        ColumnStarts = new int[targetWidth + 1];
        var k = 0;
        for (var dx = 0; dx < targetWidth; dx++)
        {
            ColumnStarts[dx] = k;
            while (k < Columns.Length && Columns[k].Target == dx)
            {
                k++;
            }
        }

        ColumnStarts[targetWidth] = k;
    }

    /// <summary>源宽度。</summary>
    public int SourceWidth { get; }

    /// <summary>源高度。</summary>
    public int SourceHeight { get; }

    /// <summary>目标宽度。</summary>
    public int TargetWidth { get; }

    /// <summary>目标高度。</summary>
    public int TargetHeight { get; }

    /// <summary>横向权重表。</summary>
    public AreaWeight[] Columns { get; }

    /// <summary>纵向权重表。</summary>
    public AreaWeight[] Rows { get; }

    /// <summary>每个目标列在 <see cref="Columns"/> 中的起点，最后一项为表长。</summary>
    public int[] ColumnStarts { get; }
}
