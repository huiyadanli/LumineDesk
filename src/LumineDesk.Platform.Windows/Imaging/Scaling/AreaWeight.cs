namespace LumineDesk.Platform.Windows.Imaging.Scaling;

/// <summary>
/// 区域插值的一项权重（原版 DecimateAlpha）：源像素 <see cref="Source"/> 以 <see cref="Alpha"/> 计入目标像素 <see cref="Target"/>。
/// 坐标是像素序号（原版乘了通道数，这里在使用时再乘）。
/// </summary>
/// <param name="Source">源像素序号。</param>
/// <param name="Target">目标像素序号。</param>
/// <param name="Alpha">权重。</param>
internal readonly record struct AreaWeight(int Source, int Target, float Alpha)
{
    /// <summary>
    /// 原版 computeResizeAreaTab：目标像素 d 覆盖源区间 [d * scale, (d + 1) * scale)，
    /// 两端不完整的像素按覆盖比例计入，中间的完整像素权重为 1 / 覆盖宽度。返回表项数。
    /// </summary>
    /// <param name="sourceSize">源尺寸。</param>
    /// <param name="targetSize">目标尺寸。</param>
    /// <param name="scale">源 / 目标比例（原版 scale）。</param>
    /// <param name="table">输出表，长度至少为 2 × 源尺寸。</param>
    public static int Compute(int sourceSize, int targetSize, double scale, AreaWeight[] table)
    {
        var k = 0;
        for (var d = 0; d < targetSize; d++)
        {
            var start = d * scale;
            var end = start + scale;
            var cellWidth = Math.Min(scale, sourceSize - start);

            var first = (int)Math.Ceiling(start);
            var last = (int)Math.Floor(end);
            last = Math.Min(last, sourceSize - 1);
            first = Math.Min(first, last);

            if (first - start > 1e-3)
            {
                table[k++] = new AreaWeight(first - 1, d, (float)((first - start) / cellWidth));
            }

            for (var s = first; s < last; s++)
            {
                table[k++] = new AreaWeight(s, d, (float)(1.0 / cellWidth));
            }

            if (end - last > 1e-3)
            {
                table[k++] = new AreaWeight(last, d, (float)(Math.Min(Math.Min(end - last, 1.0), cellWidth) / cellWidth));
            }
        }

        return k;
    }
}
