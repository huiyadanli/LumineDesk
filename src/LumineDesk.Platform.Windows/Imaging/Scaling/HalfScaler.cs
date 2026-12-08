using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace LumineDesk.Platform.Windows.Imaging.Scaling;

/// <summary>
/// BGRA 宽高都缩小一半：每个通道 (a + b + c + d + 2) &gt;&gt; 2。
/// OpenCV 在 INTER_LINEAR 和 INTER_AREA 恰好缩小一半时都走这里（resizeAreaFast_ 的 fast_mode，
/// SIMD 与标量是同一公式）。源尺寸恰为目标的两倍，没有不完整的块。
/// </summary>
internal static unsafe class HalfScaler
{
    /// <summary>缩小一半。</summary>
    /// <param name="source">源 BGRA 像素（宽高为目标的两倍）。</param>
    /// <param name="sourceStride">源每行字节数。</param>
    /// <param name="target">目标 BGRA 像素。</param>
    /// <param name="targetWidth">目标宽度。</param>
    /// <param name="targetHeight">目标高度。</param>
    /// <param name="targetStride">目标每行字节数。</param>
    /// <param name="simd">SIMD 档位；超出 CPU 支持的档位时自动降级。</param>
    public static void Scale(byte* source, int sourceStride, byte* target, int targetWidth, int targetHeight, int targetStride, SimdLevel simd)
    {
        simd = SimdSupport.Clamp(simd);
        for (var dy = 0; dy < targetHeight; dy++)
        {
            var row0 = source + (nint)dy * 2 * sourceStride;
            var row1 = row0 + sourceStride;
            var output = target + (nint)dy * targetStride;
            var dx = simd switch
            {
                SimdLevel.Avx2 => RowAvx2(row0, row1, output, targetWidth),
                SimdLevel.Sse41 => RowSse(row0, row1, output, targetWidth),
                _ => 0,
            };

            for (; dx < targetWidth; dx++)
            {
                var a = row0 + dx * 8;
                var b = row1 + dx * 8;
                for (var c = 0; c < 4; c++)
                {
                    output[dx * 4 + c] = (byte)((a[c] + a[c + 4] + b[c] + b[c + 4] + 2) >> 2);
                }
            }
        }
    }

    /// <summary>AVX2：每次 8 个目标像素，返回处理到的位置。</summary>
    private static int RowAvx2(byte* row0, byte* row1, byte* output, int width)
    {
        var dx = 0;
        for (; dx + 8 <= width; dx += 8)
        {
            var first = Average4(Avx.LoadVector256(row0 + dx * 8), Avx.LoadVector256(row1 + dx * 8));
            var second = Average4(Avx.LoadVector256(row0 + dx * 8 + 32), Avx.LoadVector256(row1 + dx * 8 + 32));

            // first 的两个 128 位分道是目标像素 0-1、2-3，second 是 4-5、6-7；packus 按分道合并后再调回顺序
            var packed = Avx2.PackUnsignedSaturate(first, second).AsInt64();
            Avx.Store(output + dx * 4, Avx2.Permute4x64(packed, 0b11_01_10_00).AsByte());
        }

        return dx;
    }

    /// <summary>8 个源像素 × 2 行 → 4 个目标像素（16 位，每个 128 位分道 2 个）。</summary>
    private static Vector256<short> Average4(Vector256<byte> top, Vector256<byte> bottom)
    {
        // 每个分道 4 个源像素：低半为像素 0、1，高半为像素 2、3（扩展到 16 位并把两行相加）
        var zero = Vector256<byte>.Zero;
        var low = Avx2.UnpackLow(top, zero).AsInt16() + Avx2.UnpackLow(bottom, zero).AsInt16();
        var high = Avx2.UnpackHigh(top, zero).AsInt16() + Avx2.UnpackHigh(bottom, zero).AsInt16();

        // 左右像素相加：(0, 2) + (1, 3)
        var left = Avx2.UnpackLow(low.AsInt64(), high.AsInt64()).AsInt16();
        var right = Avx2.UnpackHigh(low.AsInt64(), high.AsInt64()).AsInt16();
        return (left + right + Vector256.Create((short)2)) >> 2;
    }

    /// <summary>SSE4.1：每次 4 个目标像素，返回处理到的位置。</summary>
    private static int RowSse(byte* row0, byte* row1, byte* output, int width)
    {
        var dx = 0;
        for (; dx + 4 <= width; dx += 4)
        {
            var first = Average2(Sse2.LoadVector128(row0 + dx * 8), Sse2.LoadVector128(row1 + dx * 8));
            var second = Average2(Sse2.LoadVector128(row0 + dx * 8 + 16), Sse2.LoadVector128(row1 + dx * 8 + 16));
            Sse2.Store(output + dx * 4, Sse2.PackUnsignedSaturate(first, second));
        }

        return dx;
    }

    /// <summary>4 个源像素 × 2 行 → 2 个目标像素（16 位）。</summary>
    private static Vector128<short> Average2(Vector128<byte> top, Vector128<byte> bottom)
    {
        var zero = Vector128<byte>.Zero;
        var low = Sse2.UnpackLow(top, zero).AsInt16() + Sse2.UnpackLow(bottom, zero).AsInt16();
        var high = Sse2.UnpackHigh(top, zero).AsInt16() + Sse2.UnpackHigh(bottom, zero).AsInt16();
        var left = Sse2.UnpackLow(low.AsInt64(), high.AsInt64()).AsInt16();
        var right = Sse2.UnpackHigh(low.AsInt64(), high.AsInt64()).AsInt16();
        return (left + right + Vector128.Create((short)2)) >> 2;
    }
}
