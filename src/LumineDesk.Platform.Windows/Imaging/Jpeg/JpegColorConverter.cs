using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace LumineDesk.Platform.Windows.Imaging.Jpeg;

/// <summary>
/// 颜色转换（jccolor.c 的 rgb_ycc_convert）与 4:2:0 色度下采样（jcsample.c 的 h2v2_downsample）。
/// <para>
/// 定点系数 FIX(x) = (int)(x * 65536 + 0.5)。原版查表求和与这里的直接乘加是同一组整数运算，结果相同：
/// Y = (FIX(0.299)R + FIX(0.587)G + FIX(0.114)B + 2^15) >> 16，
/// Cb = (-FIX(0.16874)R - FIX(0.33126)G + 2^15 B + (128 &lt;&lt; 16) + 2^15 - 1) >> 16，
/// Cr = (2^15 R - FIX(0.41869)G - FIX(0.08131)B + (128 &lt;&lt; 16) + 2^15 - 1) >> 16。
/// </para>
/// <para>
/// SIMD 实现与 libjpeg-turbo 的 jccolext-avx2 / jccolext-sse2 相同：把 FIX(0.587) 拆成 FIX(0.337) + 2^14，
/// 使所有系数都放得进 16 位，用 pmaddwd 成对乘加。AVX2 每次 8 个像素一组，SSE4.1 每次 4 个像素一组，算法相同。
/// </para>
/// </summary>
internal static unsafe class JpegColorConverter
{
    /// <summary>定点小数位数。</summary>
    private const int ScaleBits = 16;

    /// <summary>Y 的舍入量。</summary>
    private const int OneHalf = 1 << (ScaleBits - 1);

    /// <summary>Cb、Cr 的偏移与舍入量（原版的 CBCR_OFFSET + ONE_HALF - 1）。</summary>
    private const int ChromaOffset = (128 << ScaleBits) + OneHalf - 1;

    /// <summary>FIX(0.29900)。</summary>
    private static readonly int RY = Fix(0.29900);

    /// <summary>FIX(0.58700)。</summary>
    private static readonly int GY = Fix(0.58700);

    /// <summary>FIX(0.11400)。</summary>
    private static readonly int BY = Fix(0.11400);

    /// <summary>FIX(0.16874)。</summary>
    private static readonly int RCb = Fix(0.16874);

    /// <summary>FIX(0.33126)。</summary>
    private static readonly int GCb = Fix(0.33126);

    /// <summary>FIX(0.41869)。</summary>
    private static readonly int GCr = Fix(0.41869);

    /// <summary>FIX(0.08131)。</summary>
    private static readonly int BCr = Fix(0.08131);

    /// <summary>每个像素取出 (R, G) 两个 16 位数。</summary>
    private static readonly Vector256<byte> ShuffleRg = Repeat(2, 0x80, 1, 0x80, 6, 0x80, 5, 0x80, 10, 0x80, 9, 0x80, 14, 0x80, 13, 0x80);

    /// <summary>每个像素取出 (B, G) 两个 16 位数。</summary>
    private static readonly Vector256<byte> ShuffleBg = Repeat(0, 0x80, 1, 0x80, 4, 0x80, 5, 0x80, 8, 0x80, 9, 0x80, 12, 0x80, 13, 0x80);

    /// <summary>每 128 位中的 4 个 BGR 像素展开为 BGRX。</summary>
    private static readonly Vector256<byte> ShuffleBgrToBgrx = Repeat(0, 1, 2, 0x80, 3, 4, 5, 0x80, 6, 7, 8, 0x80, 9, 10, 11, 0x80);

    /// <summary>让高 128 位从第 12 字节开始（BGR 的第 4 个像素）。</summary>
    private static readonly Vector256<int> BgrLanePermute = Vector256.Create(0, 1, 2, 3, 3, 4, 5, 6);

    /// <summary>Y 的 (R, G) 系数：FIX(0.299)、FIX(0.337)。</summary>
    private static readonly Vector256<short> YRg = Pair(RY, GY - (1 << 14));

    /// <summary>Y 的 (B, G) 系数：FIX(0.114)、2^14。</summary>
    private static readonly Vector256<short> YBg = Pair(BY, 1 << 14);

    /// <summary>Cb 的 (R, G) 系数。</summary>
    private static readonly Vector256<short> CbRg = Pair(-RCb, -GCb);

    /// <summary>Cr 的 (B, G) 系数。</summary>
    private static readonly Vector256<short> CrBg = Pair(-BCr, -GCr);

    /// <summary>下采样的舍入偏置：1、2 交替（原版的 bias ^= 3）。</summary>
    private static readonly Vector256<short> DownsampleBias = Pair(1, 2);

    /// <summary>128 位版本：每个像素取出 (R, G)。</summary>
    private static readonly Vector128<byte> ShuffleRg128 = ShuffleRg.GetLower();

    /// <summary>128 位版本：每个像素取出 (B, G)。</summary>
    private static readonly Vector128<byte> ShuffleBg128 = ShuffleBg.GetLower();

    /// <summary>128 位版本：4 个 BGR 像素展开为 BGRX。</summary>
    private static readonly Vector128<byte> ShuffleBgrToBgrx128 = ShuffleBgrToBgrx.GetLower();

    /// <summary>
    /// 把一行像素转换为 Y、Cb、Cr 三个全分辨率平面行，长度为 <paramref name="width"/>。
    /// </summary>
    public static void ConvertRow(byte* source, JpegPixelFormat format, int width, byte* y, byte* cb, byte* cr, SimdLevel simd)
    {
        var bgra = format == JpegPixelFormat.Bgra32;
        var x = simd switch
        {
            SimdLevel.Avx2 => bgra ? ConvertBgraAvx2(source, width, y, cb, cr) : ConvertBgrAvx2(source, width, y, cb, cr),
            SimdLevel.Sse41 => bgra ? ConvertBgraSse(source, width, y, cb, cr) : ConvertBgrSse(source, width, y, cb, cr),
            _ => 0,
        };

        var bytesPerPixel = format == JpegPixelFormat.Bgra32 ? 4 : 3;
        for (; x < width; x++)
        {
            var pixel = source + x * bytesPerPixel;
            int b = pixel[0], g = pixel[1], r = pixel[2];
            y[x] = (byte)((RY * r + GY * g + BY * b + OneHalf) >> ScaleBits);
            cb[x] = (byte)((-RCb * r - GCb * g + (b << 15) + ChromaOffset) >> ScaleBits);
            cr[x] = (byte)(((r << 15) - GCr * g - BCr * b + ChromaOffset) >> ScaleBits);
        }
    }

    /// <summary>
    /// h2v2 下采样：每 2×2 个全分辨率样本取 (和 + 偏置) >> 2，偏置在每行内按 1、2 交替。
    /// 输入两行的长度至少为 2 * <paramref name="outputColumns"/>。
    /// </summary>
    public static void Downsample(byte* row0, byte* row1, byte* output, int outputColumns, SimdLevel simd)
    {
        var column = 0;
        if (simd == SimdLevel.Avx2)
        {
            var ones = Vector256.Create((sbyte)1);
            for (; column + 16 <= outputColumns; column += 16)
            {
                var top = Avx2.MultiplyAddAdjacent(Avx.LoadVector256(row0 + column * 2), ones);
                var bottom = Avx2.MultiplyAddAdjacent(Avx.LoadVector256(row1 + column * 2), ones);
                var sum = (top + bottom + DownsampleBias) >>> 2;
                Sse2.Store(output + column, Sse2.PackUnsignedSaturate(sum.GetLower(), sum.GetUpper()));
            }
        }
        else if (simd == SimdLevel.Sse41)
        {
            var ones = Vector128.Create((sbyte)1);
            var bias = DownsampleBias.GetLower();
            for (; column + 16 <= outputColumns; column += 16)
            {
                var x = column * 2;
                var first = (Ssse3.MultiplyAddAdjacent(Sse2.LoadVector128(row0 + x), ones)
                    + Ssse3.MultiplyAddAdjacent(Sse2.LoadVector128(row1 + x), ones) + bias) >>> 2;
                var second = (Ssse3.MultiplyAddAdjacent(Sse2.LoadVector128(row0 + x + 16), ones)
                    + Ssse3.MultiplyAddAdjacent(Sse2.LoadVector128(row1 + x + 16), ones) + bias) >>> 2;
                Sse2.Store(output + column, Sse2.PackUnsignedSaturate(first, second));
            }
        }

        for (; column < outputColumns; column++)
        {
            var bias = 1 + (column & 1);
            var x = column * 2;
            output[column] = (byte)((row0[x] + row0[x + 1] + row1[x] + row1[x + 1] + bias) >> 2);
        }
    }

    /// <summary>AVX2：每次 16 个 BGRA 像素，返回处理到的位置。</summary>
    private static int ConvertBgraAvx2(byte* source, int width, byte* y, byte* cb, byte* cr)
    {
        var x = 0;
        for (; x + 16 <= width; x += 16)
        {
            Convert8(Avx.LoadVector256(source + x * 4), out var y0, out var cb0, out var cr0);
            Convert8(Avx.LoadVector256(source + x * 4 + 32), out var y1, out var cb1, out var cr1);
            StorePacked(y + x, y0, y1);
            StorePacked(cb + x, cb0, cb1);
            StorePacked(cr + x, cr0, cr1);
        }

        return x;
    }

    /// <summary>
    /// AVX2：每次 16 个 BGR 像素，返回处理到的位置。每 8 个像素读 32 字节，
    /// 所以只处理到距行尾至少 19 个像素的位置，避免越界读。
    /// </summary>
    private static int ConvertBgrAvx2(byte* source, int width, byte* y, byte* cb, byte* cr)
    {
        var x = 0;
        for (; x + 19 <= width; x += 16)
        {
            Convert8(LoadBgr(source + x * 3), out var y0, out var cb0, out var cr0);
            Convert8(LoadBgr(source + x * 3 + 24), out var y1, out var cb1, out var cr1);
            StorePacked(y + x, y0, y1);
            StorePacked(cb + x, cb0, cb1);
            StorePacked(cr + x, cr0, cr1);
        }

        return x;
    }

    /// <summary>SSE4.1：每次 16 个 BGRA 像素，返回处理到的位置。</summary>
    private static int ConvertBgraSse(byte* source, int width, byte* y, byte* cb, byte* cr)
    {
        var x = 0;
        for (; x + 16 <= width; x += 16)
        {
            var pixels = source + x * 4;
            Convert4(Sse2.LoadVector128(pixels), out var y0, out var cb0, out var cr0);
            Convert4(Sse2.LoadVector128(pixels + 16), out var y1, out var cb1, out var cr1);
            Convert4(Sse2.LoadVector128(pixels + 32), out var y2, out var cb2, out var cr2);
            Convert4(Sse2.LoadVector128(pixels + 48), out var y3, out var cb3, out var cr3);
            StorePacked(y + x, y0, y1, y2, y3);
            StorePacked(cb + x, cb0, cb1, cb2, cb3);
            StorePacked(cr + x, cr0, cr1, cr2, cr3);
        }

        return x;
    }

    /// <summary>
    /// SSE4.1：每次 16 个 BGR 像素，返回处理到的位置。每 4 个像素读 16 字节，
    /// 所以只处理到距行尾至少 18 个像素的位置，避免越界读。
    /// </summary>
    private static int ConvertBgrSse(byte* source, int width, byte* y, byte* cb, byte* cr)
    {
        var x = 0;
        for (; x + 18 <= width; x += 16)
        {
            var pixels = source + x * 3;
            Convert4(Ssse3.Shuffle(Sse2.LoadVector128(pixels), ShuffleBgrToBgrx128), out var y0, out var cb0, out var cr0);
            Convert4(Ssse3.Shuffle(Sse2.LoadVector128(pixels + 12), ShuffleBgrToBgrx128), out var y1, out var cb1, out var cr1);
            Convert4(Ssse3.Shuffle(Sse2.LoadVector128(pixels + 24), ShuffleBgrToBgrx128), out var y2, out var cb2, out var cr2);
            Convert4(Ssse3.Shuffle(Sse2.LoadVector128(pixels + 36), ShuffleBgrToBgrx128), out var y3, out var cb3, out var cr3);
            StorePacked(y + x, y0, y1, y2, y3);
            StorePacked(cb + x, cb0, cb1, cb2, cb3);
            StorePacked(cr + x, cr0, cr1, cr2, cr3);
        }

        return x;
    }

    /// <summary>4 个 BGRX 像素 → 4 个 Y、Cb、Cr（32 位）。与 <see cref="Convert8"/> 相同的运算。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Convert4(Vector128<byte> pixels, out Vector128<int> y, out Vector128<int> cb, out Vector128<int> cr)
    {
        var rg = Ssse3.Shuffle(pixels, ShuffleRg128).AsInt16();
        var bg = Ssse3.Shuffle(pixels, ShuffleBg128).AsInt16();
        var packed = pixels.AsInt32();
        y = (Sse2.MultiplyAddAdjacent(rg, YRg.GetLower()) + Sse2.MultiplyAddAdjacent(bg, YBg.GetLower()) + Vector128.Create(OneHalf)) >> ScaleBits;
        cb = (Sse2.MultiplyAddAdjacent(rg, CbRg.GetLower()) + ((packed & Vector128.Create(0xFF)) << 15) + Vector128.Create(ChromaOffset)) >> ScaleBits;
        cr = (Sse2.MultiplyAddAdjacent(bg, CrBg.GetLower()) + ((packed & Vector128.Create(0xFF0000)) >>> 1) + Vector128.Create(ChromaOffset)) >> ScaleBits;
    }

    /// <summary>四组 4 个 32 位值（0..255）按顺序写成 16 个字节。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StorePacked(byte* destination, Vector128<int> a, Vector128<int> b, Vector128<int> c, Vector128<int> d) =>
        Sse2.Store(destination, Sse2.PackUnsignedSaturate(Sse2.PackSignedSaturate(a, b), Sse2.PackSignedSaturate(c, d)));

    /// <summary>读 8 个 BGR 像素并展开成 BGRX 排列。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<byte> LoadBgr(byte* source)
    {
        var raw = Avx2.PermuteVar8x32(Avx.LoadVector256(source).AsInt32(), BgrLanePermute).AsByte();
        return Avx2.Shuffle(raw, ShuffleBgrToBgrx);
    }

    /// <summary>8 个 BGRX 像素 → 8 个 Y、Cb、Cr（32 位）。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Convert8(Vector256<byte> pixels, out Vector256<int> y, out Vector256<int> cb, out Vector256<int> cr)
    {
        var rg = Avx2.Shuffle(pixels, ShuffleRg).AsInt16();
        var bg = Avx2.Shuffle(pixels, ShuffleBg).AsInt16();
        var packed = pixels.AsInt32();
        y = (Avx2.MultiplyAddAdjacent(rg, YRg) + Avx2.MultiplyAddAdjacent(bg, YBg) + Vector256.Create(OneHalf)) >> ScaleBits;
        cb = (Avx2.MultiplyAddAdjacent(rg, CbRg) + ((packed & Vector256.Create(0xFF)) << 15) + Vector256.Create(ChromaOffset)) >> ScaleBits;
        cr = (Avx2.MultiplyAddAdjacent(bg, CrBg) + ((packed & Vector256.Create(0xFF0000)) >>> 1) + Vector256.Create(ChromaOffset)) >> ScaleBits;
    }

    /// <summary>两组 8 个 32 位值（0..255）按顺序写成 16 个字节。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StorePacked(byte* destination, Vector256<int> first, Vector256<int> second)
    {
        // packssdw 在每个 128 位内交错两组输入，再按 64 位重排回原顺序
        var words = Avx2.PackSignedSaturate(first, second);
        words = Avx2.Permute4x64(words.AsInt64(), 0b11_01_10_00).AsInt16();
        Sse2.Store(destination, Sse2.PackUnsignedSaturate(words.GetLower(), words.GetUpper()));
    }

    /// <summary>FIX(x)：定点化并四舍五入。</summary>
    private static int Fix(double value) => (int)(value * (1 << ScaleBits) + 0.5);

    /// <summary>16 位数对 (a, b) 重复填满 256 位。</summary>
    private static Vector256<short> Pair(int first, int second) =>
        Vector256.Create((int)((ushort)first | ((uint)(ushort)second << 16))).AsInt16();

    /// <summary>同一组 16 字节填入两个 128 位。</summary>
    private static Vector256<byte> Repeat(params byte[] lane)
    {
        var bytes = new byte[32];
        lane.CopyTo(bytes, 0);
        lane.CopyTo(bytes, 16);
        return Vector256.Create(bytes);
    }
}
