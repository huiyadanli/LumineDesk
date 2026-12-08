namespace LumineDesk.Platform.Windows.Imaging.Scaling;

/// <summary>
/// 一个方向的缩放比例，与 OpenCV <c>hal::resize</c> 相同的计算：inv_scale = 目标 / 源，scale = 1 / inv_scale，
/// iscale = saturate_cast&lt;int&gt;(scale)（四舍六入五取偶），比例为整数指 |scale - iscale| &lt; DBL_EPSILON。
/// </summary>
/// <param name="Inverse">inv_scale。</param>
/// <param name="Scale">scale。</param>
/// <param name="Integer">iscale。</param>
/// <param name="IsInteger">比例是否为整数。</param>
internal readonly record struct ResizeScale(double Inverse, double Scale, int Integer, bool IsInteger)
{
    /// <summary>C 的 DBL_EPSILON（不是 <see cref="double.Epsilon"/>）。</summary>
    public const double DoubleEpsilon = 2.220446049250313e-16;

    /// <summary>计算一个方向的比例。</summary>
    public static ResizeScale Of(int source, int target)
    {
        var inverse = (double)target / source;
        var scale = 1.0 / inverse;
        var rounded = Math.Round(scale, MidpointRounding.ToEven);
        var integer = rounded >= int.MaxValue ? int.MaxValue : (int)rounded;
        return new ResizeScale(inverse, scale, integer, Math.Abs(scale - integer) < DoubleEpsilon);
    }

    /// <summary>宽高是否都恰好缩小一半（INTER_LINEAR 和 INTER_AREA 此时都用 2×2 平均）。</summary>
    public static bool IsExactHalf(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        var x = Of(sourceWidth, targetWidth);
        var y = Of(sourceHeight, targetHeight);
        return x.IsInteger && y.IsInteger && x.Integer == 2 && y.Integer == 2;
    }
}
