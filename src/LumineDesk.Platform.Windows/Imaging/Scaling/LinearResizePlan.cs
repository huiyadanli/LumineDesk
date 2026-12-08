namespace LumineDesk.Platform.Windows.Imaging.Scaling;

/// <summary>
/// 一组（源尺寸, 目标尺寸）的双线性缩放坐标和权重表，逐段移植 OpenCV 4.14 <c>hal::resize</c> 中
/// INTER_LINEAR（以及 INTER_AREA 在放大时退化成的双线性变体）对 8 位图像的系数计算。只支持 4 通道（BGRA）。
/// <para>
/// 原版：fx = (float)((dx + 0.5) * scale_x - 0.5)，sx = cvFloor(fx)，fx -= sx；越过左边界时 fx = 0、sx = 0，
/// 越过右边界时 fx = 0、sx = 源宽 - 1；权重为 saturate_cast&lt;short&gt;((1 - fx) * 2048) 和 saturate_cast&lt;short&gt;(fx * 2048)
/// （float 乘法后按“四舍六入五取偶”取整）。纵向相同。
/// </para>
/// </summary>
internal sealed class LinearResizePlan
{
    /// <summary>权重的定点倍数（INTER_RESIZE_COEF_SCALE）。</summary>
    public const int CoefficientScale = 2048;

    /// <summary>用缓存的表初始化。</summary>
    private LinearResizePlan(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, bool areaMode)
    {
        SourceWidth = sourceWidth;
        SourceHeight = sourceHeight;
        TargetWidth = targetWidth;
        TargetHeight = targetHeight;
        AreaMode = areaMode;
        SourceOffsets = GC.AllocateArray<int>(targetWidth, pinned: true);
        Alphas = GC.AllocateArray<short>(targetWidth * 8, pinned: true);
        Rows = new int[targetHeight];
        Betas = new short[targetHeight * 2];
    }

    /// <summary>源宽度。</summary>
    public int SourceWidth { get; }

    /// <summary>源高度。</summary>
    public int SourceHeight { get; }

    /// <summary>目标宽度。</summary>
    public int TargetWidth { get; }

    /// <summary>目标高度。</summary>
    public int TargetHeight { get; }

    /// <summary>是否 INTER_AREA 的双线性变体（坐标公式不同，见 <see cref="Create"/>）。</summary>
    public bool AreaMode { get; }

    /// <summary>每个目标列左侧源像素的字节偏移（sx * 4），固定地址。</summary>
    public int[] SourceOffsets { get; }

    /// <summary>
    /// 每个目标列 8 个权重 (a0, a1, a0, a1, a0, a1, a0, a1)：4 个通道各一对，
    /// 与按通道交错排列的左右两个像素直接做 pmaddwd。固定地址。
    /// </summary>
    public short[] Alphas { get; }

    /// <summary>
    /// 从这一列起右侧像素超出源图（原版 xmax），只取左侧像素乘以 2048；这些列的 a1 一定为 0。
    /// 在它之前的列可以安全地一次读两个相邻像素。
    /// </summary>
    public int TwoPixelColumns { get; private set; }

    /// <summary>每个目标行上方源行号（可能为负或越界，使用时夹到源图范围内）。</summary>
    public int[] Rows { get; }

    /// <summary>每个目标行的权重 (b0, b1)。</summary>
    public short[] Betas { get; }

    /// <summary>计算坐标和权重表。</summary>
    /// <param name="sourceWidth">源宽度。</param>
    /// <param name="sourceHeight">源高度。</param>
    /// <param name="targetWidth">目标宽度。</param>
    /// <param name="targetHeight">目标高度。</param>
    /// <param name="areaMode">INTER_AREA 在缩放比例小于 1 时退化成的双线性变体。</param>
    public static LinearResizePlan Create(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, bool areaMode)
    {
        var plan = new LinearResizePlan(sourceWidth, sourceHeight, targetWidth, targetHeight, areaMode);

        // 与原版相同的双精度比例：inv_scale = 目标 / 源，scale = 1 / inv_scale
        var inverseScaleX = (double)targetWidth / sourceWidth;
        var inverseScaleY = (double)targetHeight / sourceHeight;
        var scaleX = 1.0 / inverseScaleX;
        var scaleY = 1.0 / inverseScaleY;

        var twoPixelColumns = targetWidth;
        for (var dx = 0; dx < targetWidth; dx++)
        {
            var (sx, fx) = Coordinate(dx, scaleX, inverseScaleX, areaMode);

            // 原版 ksize2 = 1：sx < 0 时取第 0 列；sx + 1 超出右边界时只用最右一列
            if (sx < 0)
            {
                fx = 0;
                sx = 0;
            }

            if (sx + 1 >= sourceWidth)
            {
                twoPixelColumns = Math.Min(twoPixelColumns, dx);
                if (sx >= sourceWidth - 1)
                {
                    fx = 0;
                    sx = sourceWidth - 1;
                }
            }

            plan.SourceOffsets[dx] = sx * 4;
            var a0 = SaturateShort((1f - fx) * CoefficientScale);
            var a1 = SaturateShort(fx * CoefficientScale);
            for (var c = 0; c < 4; c++)
            {
                plan.Alphas[dx * 8 + c * 2] = a0;
                plan.Alphas[dx * 8 + c * 2 + 1] = a1;
            }
        }

        plan.TwoPixelColumns = twoPixelColumns;

        for (var dy = 0; dy < targetHeight; dy++)
        {
            // 纵向不做边界修正，取行时再夹到范围内（原版 resizeGeneric_Invoker 的 clip）
            var (sy, fy) = Coordinate(dy, scaleY, inverseScaleY, areaMode);
            plan.Rows[dy] = sy;
            plan.Betas[dy * 2] = SaturateShort((1f - fy) * CoefficientScale);
            plan.Betas[dy * 2 + 1] = SaturateShort(fy * CoefficientScale);
        }

        return plan;
    }

    /// <summary>源坐标的整数部分和小数部分（float）。</summary>
    private static (int Index, float Fraction) Coordinate(int d, double scale, double inverseScale, bool areaMode)
    {
        if (!areaMode)
        {
            var f = (float)((d + 0.5) * scale - 0.5);
            var s = Floor(f);
            return (s, f - s);
        }

        // INTER_AREA 的双线性变体：sx = cvFloor(dx * scale)，fx = (float)((dx + 1) - (sx + 1) * inv_scale)，取小数部分
        var index = Floor(d * scale);
        var fraction = (float)((d + 1) - (index + 1) * inverseScale);
        fraction = fraction <= 0 ? 0f : fraction - Floor(fraction);
        return (index, fraction);
    }

    /// <summary>cvFloor(float)。</summary>
    private static int Floor(float value) => (int)MathF.Floor(value);

    /// <summary>cvFloor(double)。</summary>
    private static int Floor(double value) => (int)Math.Floor(value);

    /// <summary>saturate_cast&lt;short&gt;(float)：四舍六入五取偶后饱和到 16 位。</summary>
    private static short SaturateShort(float value) =>
        (short)Math.Clamp((int)MathF.Round(value, MidpointRounding.ToEven), short.MinValue, short.MaxValue);
}
