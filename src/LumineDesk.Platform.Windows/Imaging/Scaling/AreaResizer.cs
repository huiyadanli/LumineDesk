using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace LumineDesk.Platform.Windows.Imaging.Scaling;

/// <summary>
/// BGRA 图像的区域插值缩小，与 OpenCV 4.14 <c>cv::resize(..., INTER_AREA)</c> 对 8UC4 的结果逐字节相同。
/// 按原版 <c>cv::resize</c> / <c>hal::resize</c> 分五种情况：
/// <list type="number">
/// <item>尺寸相同：复制。</item>
/// <item>宽高都恰好缩小一半：2×2 平均（<see cref="HalfScaler"/>）。</item>
/// <item>宽高都是整数倍（resizeAreaFast_）：块内求和 s，结果为 cvRound((float)s * (1f / 面积))，五取偶。</item>
/// <item>缩小但不是整数倍（resizeArea_）：按覆盖比例加权，float 累加，运算顺序与原版相同。</item>
/// <item>任一方向放大：退化成双线性的变体（见 <see cref="LinearResizePlan"/> 的 areaMode）。</item>
/// </list>
/// 用于画面签名（缩到 20×12），目标很小，所以只有整数倍的情况做了向量化，那也是常见分辨率的情况。
/// </summary>
internal sealed unsafe class AreaResizer
{
    /// <summary>整数倍情况下，16 位列累加最多连续累加的行数（255 × 257 &lt; 65536）。</summary>
    private const int MaxRowsPerChunk = 257;

    /// <summary>非整数倍情况一次处理的源行数。</summary>
    private const int RowsPerBatch = 4;

    /// <summary>放大方向用的双线性缩放器。</summary>
    private readonly LinearResizer _linear = new();

    /// <summary>整数倍情况：一段行的 16 位列累加，固定地址。</summary>
    private ushort[] _columnSums16 = [];

    /// <summary>整数倍情况：一个块行的 32 位列累加。</summary>
    private uint[] _columnSums32 = [];

    /// <summary>非整数倍情况上次使用的权重表（尺寸不变时复用）。</summary>
    private WeightedPlan? _weightedPlan;

    /// <summary>缩小。</summary>
    /// <param name="source">源 BGRA 像素。</param>
    /// <param name="sourceWidth">源宽度。</param>
    /// <param name="sourceHeight">源高度。</param>
    /// <param name="sourceStride">源每行字节数。</param>
    /// <param name="target">目标 BGRA 像素（紧密排列，每行 targetWidth * 4 字节）。</param>
    /// <param name="targetWidth">目标宽度。</param>
    /// <param name="targetHeight">目标高度。</param>
    /// <param name="simd">SIMD 档位；超出 CPU 支持的档位时自动降级。</param>
    public void Resize(byte* source, int sourceWidth, int sourceHeight, int sourceStride, byte* target, int targetWidth, int targetHeight, SimdLevel simd)
    {
        simd = SimdSupport.Clamp(simd);
        var targetStride = targetWidth * 4;
        if (sourceWidth == targetWidth && sourceHeight == targetHeight)
        {
            for (var y = 0; y < sourceHeight; y++)
            {
                Buffer.MemoryCopy(source + (nint)y * sourceStride, target + y * targetStride, targetStride, targetStride);
            }

            return;
        }

        var horizontal = ResizeScale.Of(sourceWidth, targetWidth);
        var vertical = ResizeScale.Of(sourceHeight, targetHeight);
        if (horizontal.Scale >= 1 && vertical.Scale >= 1)
        {
            if (horizontal.IsInteger && vertical.IsInteger)
            {
                if (horizontal.Integer == 2 && vertical.Integer == 2)
                {
                    HalfScaler.Scale(source, sourceStride, target, targetWidth, targetHeight, targetStride, simd);
                }
                else
                {
                    IntegerBlocks(source, sourceWidth, sourceStride, target, targetWidth, targetHeight, horizontal.Integer, vertical.Integer, simd);
                }
            }
            else
            {
                Weighted(source, sourceWidth, sourceHeight, sourceStride, target, targetWidth, targetHeight, horizontal.Scale, vertical.Scale);
            }

            return;
        }

        var plan = LinearResizePlan.Create(sourceWidth, sourceHeight, targetWidth, targetHeight, areaMode: true);
        _linear.Run(plan, source, sourceStride, target, targetStride, simd);
    }

    /// <summary>
    /// 整数倍（原版 resizeAreaFast_Invoker）：每个块的通道和 s，结果 saturate_cast&lt;uchar&gt;(s * scale)，scale = 1f / 面积。
    /// 先把一个块行内的各行按列累加（向量化），再按块把列加起来。
    /// </summary>
    private void IntegerBlocks(byte* source, int sourceWidth, int sourceStride, byte* target, int targetWidth, int targetHeight, int scaleX, int scaleY, SimdLevel simd)
    {
        var columns = sourceWidth * 4;
        var paddedColumns = (columns + 31) & ~31;
        if (_columnSums16.Length < paddedColumns)
        {
            _columnSums16 = GC.AllocateArray<ushort>(paddedColumns, pinned: true);
            _columnSums32 = new uint[paddedColumns];
        }

        var scale = 1f / (scaleX * scaleY);
        fixed (ushort* sums16 = _columnSums16)
        fixed (uint* sums32 = _columnSums32)
        {
            for (var dy = 0; dy < targetHeight; dy++)
            {
                // 1. 块行内各行按列累加：16 位累加最多 257 行，超过时分段并入 32 位
                new Span<uint>(sums32, columns).Clear();
                for (var first = 0; first < scaleY; first += MaxRowsPerChunk)
                {
                    var count = Math.Min(MaxRowsPerChunk, scaleY - first);
                    new Span<ushort>(sums16, columns).Clear();
                    for (var r = 0; r < count; r++)
                    {
                        AccumulateRow(source + (nint)(dy * scaleY + first + r) * sourceStride, sums16, columns, simd);
                    }

                    for (var i = 0; i < columns; i++)
                    {
                        sums32[i] += sums16[i];
                    }
                }

                // 2. 每个块把 scaleX 列加起来，乘以 1 / 面积后取整
                var output = target + dy * targetWidth * 4;
                for (var dx = 0; dx < targetWidth; dx++)
                {
                    var block = sums32 + dx * scaleX * 4;
                    var sum = Vector128<uint>.Zero;
                    for (var i = 0; i < scaleX; i++)
                    {
                        sum += Vector128.Load(block + i * 4);
                    }

                    for (var c = 0; c < 4; c++)
                    {
                        output[dx * 4 + c] = SaturateByte((int)sum.GetElement(c) * scale);
                    }
                }
            }
        }
    }

    /// <summary>一行字节按列加到 16 位累加器上。</summary>
    private static void AccumulateRow(byte* row, ushort* sums, int count, SimdLevel simd)
    {
        var x = 0;
        if (simd == SimdLevel.Avx2)
        {
            for (; x + 32 <= count; x += 32)
            {
                var bytes = Avx.LoadVector256(row + x);
                Avx.Store(sums + x, Avx.LoadVector256(sums + x) + Avx2.ConvertToVector256Int16(bytes.GetLower()).AsUInt16());
                Avx.Store(sums + x + 16, Avx.LoadVector256(sums + x + 16) + Avx2.ConvertToVector256Int16(bytes.GetUpper()).AsUInt16());
            }
        }
        else if (simd == SimdLevel.Sse41)
        {
            var zero = Vector128<byte>.Zero;
            for (; x + 16 <= count; x += 16)
            {
                var bytes = Sse2.LoadVector128(row + x);
                Sse2.Store(sums + x, Sse2.LoadVector128(sums + x) + Sse2.UnpackLow(bytes, zero).AsUInt16());
                Sse2.Store(sums + x + 8, Sse2.LoadVector128(sums + x + 8) + Sse2.UnpackHigh(bytes, zero).AsUInt16());
            }
        }

        for (; x < count; x++)
        {
            sums[x] += row[x];
        }
    }

    /// <summary>
    /// 非整数倍（原版 ResizeArea_Invoker，WT = float）：对每个源行，buf[d] += S[s] * alpha（按表的顺序），
    /// 再按行权重 beta 合入目标行：该目标行的第一行 sum = buf * beta，之后 sum += buf * beta。
    /// 4 个通道用一个 128 位向量，逐元素运算与原版相同（乘、加分开，不用 FMA）。
    /// <para>
    /// 原版每一项都读改写 buf[d]，要等上一项经内存转发，很慢。表项按目标像素连续排列，所以这里每个目标像素
    /// 在寄存器里从 0 开始累加、最后写一次，结果相同（原版 buf 也从 0 开始，0 + x = x）。
    /// 同时处理 4 个源行，4 条互不依赖的累加链可以并行执行。
    /// </para>
    /// </summary>
    private void Weighted(byte* source, int sourceWidth, int sourceHeight, int sourceStride, byte* target, int targetWidth, int targetHeight, double scaleX, double scaleY)
    {
        var plan = _weightedPlan;
        if (plan is null || plan.SourceWidth != sourceWidth || plan.SourceHeight != sourceHeight
            || plan.TargetWidth != targetWidth || plan.TargetHeight != targetHeight)
        {
            plan = new WeightedPlan(sourceWidth, sourceHeight, targetWidth, targetHeight, scaleX, scaleY);
            _weightedPlan = plan;
        }

        var x = plan.Columns;
        var y = plan.Rows;
        var buffers = new Vector128<float>[RowsPerBatch, targetWidth];
        var sums = new Vector128<float>[targetWidth];
        var previous = y[0].Target;
        var rows = stackalloc byte*[RowsPerBatch];
        for (var j0 = 0; j0 < y.Length; j0 += RowsPerBatch)
        {
            // 1. 横向：一批 4 个源行（不足 4 行时重复最后一行，多算的结果不用）
            var count = Math.Min(RowsPerBatch, y.Length - j0);
            for (var r = 0; r < RowsPerBatch; r++)
            {
                rows[r] = source + (nint)y[j0 + Math.Min(r, count - 1)].Source * sourceStride;
            }

            for (var dx = 0; dx < targetWidth; dx++)
            {
                Vector128<float> a0 = default, a1 = default, a2 = default, a3 = default;
                for (var k = plan.ColumnStarts[dx]; k < plan.ColumnStarts[dx + 1]; k++)
                {
                    var alpha = Vector128.Create(x[k].Alpha);
                    var offset = x[k].Source * 4;
                    a0 += ToSingle(rows[0] + offset) * alpha;
                    a1 += ToSingle(rows[1] + offset) * alpha;
                    a2 += ToSingle(rows[2] + offset) * alpha;
                    a3 += ToSingle(rows[3] + offset) * alpha;
                }

                buffers[0, dx] = a0;
                buffers[1, dx] = a1;
                buffers[2, dx] = a2;
                buffers[3, dx] = a3;
            }

            // 2. 纵向：按原版顺序逐行合入
            for (var r = 0; r < count; r++)
            {
                var beta = Vector128.Create(y[j0 + r].Alpha);
                var dy = y[j0 + r].Target;
                if (dy != previous)
                {
                    Store(sums, target + previous * targetWidth * 4);
                    for (var dx = 0; dx < targetWidth; dx++)
                    {
                        sums[dx] = beta * buffers[r, dx];
                    }

                    previous = dy;
                }
                else
                {
                    for (var dx = 0; dx < targetWidth; dx++)
                    {
                        sums[dx] += beta * buffers[r, dx];
                    }
                }
            }
        }

        Store(sums, target + previous * targetWidth * 4);
    }

    /// <summary>4 个字节 → 4 个 float。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> ToSingle(byte* pixel) =>
        Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalarUnsafe(*(uint*)pixel).AsByte())).AsInt32());

    /// <summary>一行累加结果取整写出（saturate_cast&lt;uchar&gt;(float)）。</summary>
    private static void Store(Vector128<float>[] sums, byte* output)
    {
        for (var dx = 0; dx < sums.Length; dx++)
        {
            for (var c = 0; c < 4; c++)
            {
                output[dx * 4 + c] = SaturateByte(sums[dx].GetElement(c));
            }
        }
    }

    /// <summary>saturate_cast&lt;uchar&gt;(float)：四舍六入五取偶后饱和到 0..255。</summary>
    private static byte SaturateByte(float value) => (byte)Math.Clamp((int)MathF.Round(value, MidpointRounding.ToEven), 0, 255);
}
