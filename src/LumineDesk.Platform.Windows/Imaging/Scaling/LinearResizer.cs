using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace LumineDesk.Platform.Windows.Imaging.Scaling;

/// <summary>
/// BGRA 图像的双线性缩放，与 OpenCV 4.14 <c>cv::resize(..., INTER_LINEAR)</c> 对 8UC4 的结果逐字节相同
/// （resizeGeneric_ + HResizeLinear + VResizeLinear 的 8 位特化）。
/// <para>
/// 计算分两步：
/// 1. 横向：每个目标列 H = S[sx] * a0 + S[sx + 1] * a1（精确的整数运算），存为 H &gt;&gt; 4（16 位放得下）。
/// 2. 纵向：D = (((b0 * H0) &gt;&gt; 16) + ((b1 * H1) &gt;&gt; 16) + 2) &gt;&gt; 2。这是 OpenCV 对 8 位图像的近似公式，
///    它的 SIMD 和标量代码都用这个公式（pmulhw 即 (a * b) &gt;&gt; 16）。
/// 横向结果按源行缓存，相邻目标行共用源行时不重复计算。
/// </para>
/// <para>
/// 宽高都恰好缩小一半时，OpenCV 改用 2×2 区域平均（见 <see cref="HalfScaler"/>），这里同样处理。
/// 目标与源尺寸相同时 OpenCV 直接复制，由调用方处理。
/// </para>
/// </summary>
internal sealed unsafe class LinearResizer
{
    /// <summary>上次使用的计划（尺寸不变时复用）。</summary>
    private LinearResizePlan? _plan;

    /// <summary>两行横向结果（16 位），固定地址。</summary>
    private short[] _rows = [];

    /// <summary>缩放。</summary>
    /// <param name="source">源 BGRA 像素。</param>
    /// <param name="sourceWidth">源宽度。</param>
    /// <param name="sourceHeight">源高度。</param>
    /// <param name="sourceStride">源每行字节数。</param>
    /// <param name="target">目标 BGRA 像素。</param>
    /// <param name="targetWidth">目标宽度。</param>
    /// <param name="targetHeight">目标高度。</param>
    /// <param name="targetStride">目标每行字节数。</param>
    /// <param name="simd">SIMD 档位；超出 CPU 支持的档位时自动降级。</param>
    public void Resize(
        byte* source, int sourceWidth, int sourceHeight, int sourceStride,
        byte* target, int targetWidth, int targetHeight, int targetStride, SimdLevel simd)
    {
        simd = SimdSupport.Clamp(simd);
        if (ResizeScale.IsExactHalf(sourceWidth, sourceHeight, targetWidth, targetHeight))
        {
            HalfScaler.Scale(source, sourceStride, target, targetWidth, targetHeight, targetStride, simd);
            return;
        }

        var plan = _plan;
        if (plan is null || plan.AreaMode || plan.SourceWidth != sourceWidth || plan.SourceHeight != sourceHeight
            || plan.TargetWidth != targetWidth || plan.TargetHeight != targetHeight)
        {
            plan = LinearResizePlan.Create(sourceWidth, sourceHeight, targetWidth, targetHeight, areaMode: false);
            _plan = plan;
        }

        Run(plan, source, sourceStride, target, targetStride, simd);
    }

    /// <summary>
    /// 按计划缩放（INTER_AREA 在放大方向退化成的双线性变体也用这里）。
    /// </summary>
    public void Run(LinearResizePlan plan, byte* source, int sourceStride, byte* target, int targetStride, SimdLevel simd)
    {
        simd = SimdSupport.Clamp(simd);
        // 每行目标宽度 × 4 个通道，向上取到 16 的倍数，便于整向量读写
        var rowLength = (plan.TargetWidth * 4 + 15) & ~15;
        if (_rows.Length < rowLength * 2)
        {
            _rows = GC.AllocateArray<short>(rowLength * 2, pinned: true);
        }

        fixed (short* rows = _rows)
        fixed (int* offsets = plan.SourceOffsets)
        fixed (short* alphas = plan.Alphas)
        {
            var upper = rows;
            var lower = rows + rowLength;
            int upperRow = -1, lowerRow = -1;
            var lastRow = plan.SourceHeight - 1;
            for (var dy = 0; dy < plan.TargetHeight; dy++)
            {
                var sy = plan.Rows[dy];
                var row0 = Math.Clamp(sy, 0, lastRow);
                var row1 = Math.Clamp(sy + 1, 0, lastRow);

                // 1. 横向：上一目标行的下方源行常常就是这一行的上方源行，交换缓冲区即可复用
                if (row0 != upperRow && row0 == lowerRow)
                {
                    var swap = upper;
                    upper = lower;
                    lower = swap;
                    (upperRow, lowerRow) = (lowerRow, upperRow);
                }

                if (row0 != upperRow)
                {
                    Horizontal(source + (nint)row0 * sourceStride, upper, plan, offsets, alphas, simd);
                    upperRow = row0;
                }

                if (row1 != lowerRow)
                {
                    if (row1 == upperRow)
                    {
                        Buffer.MemoryCopy(upper, lower, rowLength * sizeof(short), plan.TargetWidth * 4 * sizeof(short));
                    }
                    else
                    {
                        Horizontal(source + (nint)row1 * sourceStride, lower, plan, offsets, alphas, simd);
                    }

                    lowerRow = row1;
                }

                // 2. 纵向
                Vertical(upper, lower, plan.Betas[dy * 2], plan.Betas[dy * 2 + 1], target + (nint)dy * targetStride, plan.TargetWidth * 4, simd);
            }
        }
    }

    /// <summary>
    /// 一行横向插值：每个目标列 4 个通道 (S[sx] * a0 + S[sx + 1] * a1) &gt;&gt; 4，
    /// 超出右边界的列为 (S[sx] * 2048) &gt;&gt; 4。
    /// </summary>
    private static void Horizontal(byte* source, short* output, LinearResizePlan plan, int* offsets, short* alphas, SimdLevel simd)
    {
        var limit = plan.TwoPixelColumns;
        var dx = 0;
        if (simd == SimdLevel.Avx2)
        {
            // 每次 4 列：4 组相邻像素对，按通道交错后与权重 pmaddwd
            var interleave = Vector256.Create((byte)0, 4, 1, 5, 2, 6, 3, 7, 8, 12, 9, 13, 10, 14, 11, 15,
                0, 4, 1, 5, 2, 6, 3, 7, 8, 12, 9, 13, 10, 14, 11, 15);
            for (; dx + 4 <= limit; dx += 4)
            {
                var pairs = Vector256.Create(
                    *(ulong*)(source + offsets[dx]), *(ulong*)(source + offsets[dx + 1]),
                    *(ulong*)(source + offsets[dx + 2]), *(ulong*)(source + offsets[dx + 3])).AsByte();
                pairs = Avx2.Shuffle(pairs, interleave);
                var first = Avx2.MultiplyAddAdjacent(Avx2.ConvertToVector256Int16(pairs.GetLower()), Avx.LoadVector256(alphas + dx * 8)) >> 4;
                var second = Avx2.MultiplyAddAdjacent(Avx2.ConvertToVector256Int16(pairs.GetUpper()), Avx.LoadVector256(alphas + dx * 8 + 16)) >> 4;

                // packs 按 128 位分道：结果为第 0、2、1、3 列，调回顺序
                var packed = Avx2.PackSignedSaturate(first, second).AsInt64();
                Avx.Store(output + dx * 4, Avx2.Permute4x64(packed, 0b11_01_10_00).AsInt16());
            }
        }
        else if (simd == SimdLevel.Sse41)
        {
            var interleave = Vector128.Create((byte)0, 4, 1, 5, 2, 6, 3, 7, 8, 12, 9, 13, 10, 14, 11, 15);
            for (; dx + 2 <= limit; dx += 2)
            {
                var pairs = Ssse3.Shuffle(Vector128.Create(*(ulong*)(source + offsets[dx]), *(ulong*)(source + offsets[dx + 1])).AsByte(), interleave);
                var first = Sse2.MultiplyAddAdjacent(Sse41.ConvertToVector128Int16(pairs), Sse2.LoadVector128(alphas + dx * 8)) >> 4;
                var second = Sse2.MultiplyAddAdjacent(Sse41.ConvertToVector128Int16(Sse2.ShiftRightLogical128BitLane(pairs, 8)), Sse2.LoadVector128(alphas + dx * 8 + 8)) >> 4;
                Sse2.Store(output + dx * 4, Sse2.PackSignedSaturate(first, second));
            }
        }

        // 标量：剩余的列（原版 HResizeLinear）
        for (; dx < plan.TargetWidth; dx++)
        {
            var left = source + offsets[dx];
            var a0 = alphas[dx * 8];
            var a1 = alphas[dx * 8 + 1];
            for (var c = 0; c < 4; c++)
            {
                var value = dx < limit ? left[c] * a0 + left[c + 4] * a1 : left[c] * LinearResizePlan.CoefficientScale;
                output[dx * 4 + c] = (short)(value >> 4);
            }
        }
    }

    /// <summary>纵向插值一行（原版 VResizeLinear 的 8 位特化）。</summary>
    private static void Vertical(short* upper, short* lower, short b0, short b1, byte* output, int count, SimdLevel simd)
    {
        var x = 0;
        if (simd == SimdLevel.Avx2)
        {
            var beta0 = Vector256.Create(b0);
            var beta1 = Vector256.Create(b1);
            var two = Vector256.Create((short)2);
            for (; x + 32 <= count; x += 32)
            {
                var first = (Avx2.MultiplyHigh(Avx.LoadVector256(upper + x), beta0) + Avx2.MultiplyHigh(Avx.LoadVector256(lower + x), beta1) + two) >> 2;
                var second = (Avx2.MultiplyHigh(Avx.LoadVector256(upper + x + 16), beta0) + Avx2.MultiplyHigh(Avx.LoadVector256(lower + x + 16), beta1) + two) >> 2;
                var packed = Avx2.PackUnsignedSaturate(first, second).AsInt64();
                Avx.Store(output + x, Avx2.Permute4x64(packed, 0b11_01_10_00).AsByte());
            }
        }

        if (simd >= SimdLevel.Sse41)
        {
            var beta0 = Vector128.Create(b0);
            var beta1 = Vector128.Create(b1);
            var two = Vector128.Create((short)2);
            for (; x + 16 <= count; x += 16)
            {
                var first = (Sse2.MultiplyHigh(Sse2.LoadVector128(upper + x), beta0) + Sse2.MultiplyHigh(Sse2.LoadVector128(lower + x), beta1) + two) >> 2;
                var second = (Sse2.MultiplyHigh(Sse2.LoadVector128(upper + x + 8), beta0) + Sse2.MultiplyHigh(Sse2.LoadVector128(lower + x + 8), beta1) + two) >> 2;
                Sse2.Store(output + x, Sse2.PackUnsignedSaturate(first, second));
            }
        }

        for (; x < count; x++)
        {
            output[x] = VerticalPixel(upper[x], lower[x], b0, b1);
        }
    }

    /// <summary>纵向插值一个值：(((b0 * h0) &gt;&gt; 16) + ((b1 * h1) &gt;&gt; 16) + 2) &gt;&gt; 2。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte VerticalPixel(short h0, short h1, short b0, short b1) =>
        (byte)Math.Clamp((((b0 * h0) >> 16) + ((b1 * h1) >> 16) + 2) >> 2, 0, 255);
}
