using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace LumineDesk.Platform.Windows.Imaging.Jpeg;

/// <summary>
/// 8×8 块的正向 DCT 与量化：jcdctmgr.c 的 forward_DCT（convsamp → jpeg_fdct_islow → quantize）。
/// <para>
/// jpeg_fdct_islow（jfdctint.c）先按行、再按列做 LL&amp;M 整数 DCT，CONST_BITS = 13，PASS1_BITS = 2，
/// 第一遍结果放大 4 倍，第二遍去掉，最终放大 8 倍。两遍的舍入位置必须与原版相同，所以不能交换行列顺序。
/// 两遍的中间结果都在 16 位以内（8 位样本时第一遍最大 4096，第二遍最大 8192），
/// 与 libjpeg-turbo 用 16 位 DCTELEM 保存的结果相同。
/// </para>
/// <para>
/// AVX2 实现：先把 8×8 字节转置，使每个向量的 8 个 32 位通道是 8 行的同一列，第一遍按通道并行处理 8 行；
/// 转置后第二遍并行处理 8 列。乘法用 vpmaddwd：把两个 16 位输入放进一个 32 位通道，一条指令完成两次乘法再相加。
/// 为此把原版的乘法展开成输入的线性组合并预先合并系数（例如第 2 项 = tmp13·(c0.541+c0.765) + tmp12·c0.541），
/// 都是精确的整数运算，舍入位置不变，所以结果与 C 实现逐位相同。输入都在 16 位以内（第一遍 ±255 级，第二遍 ±16384 以内）。
/// 第二遍的结果压成 16 位后，按 libjpeg-turbo 的 jquanti-avx2 量化（见 <see cref="JpegQuantTable"/>）。
/// </para>
/// <para>
/// SSE4.1 实现与 AVX2 实现的运算完全相同，只是每个向量 4 个通道：8 行分成前 4 行和后 4 行各做一次，
/// 两遍之间的 8×8 转置拆成 4 个 4×4 转置。
/// </para>
/// </summary>
internal static unsafe class JpegForwardDct
{
    /// <summary>FIX(0.298631336)，CONST_BITS = 13。</summary>
    private const int Fix0298631336 = 2446;

    /// <summary>FIX(0.390180644)。</summary>
    private const int Fix0390180644 = 3196;

    /// <summary>FIX(0.541196100)。</summary>
    private const int Fix0541196100 = 4433;

    /// <summary>FIX(0.765366865)。</summary>
    private const int Fix0765366865 = 6270;

    /// <summary>FIX(0.899976223)。</summary>
    private const int Fix0899976223 = 7373;

    /// <summary>FIX(1.175875602)。</summary>
    private const int Fix1175875602 = 9633;

    /// <summary>FIX(1.501321110)。</summary>
    private const int Fix1501321110 = 12299;

    /// <summary>FIX(1.847759065)。</summary>
    private const int Fix1847759065 = 15137;

    /// <summary>FIX(1.961570560)。</summary>
    private const int Fix1961570560 = 16069;

    /// <summary>FIX(2.053119869)。</summary>
    private const int Fix2053119869 = 16819;

    /// <summary>FIX(2.562915447)。</summary>
    private const int Fix2562915447 = 20995;

    /// <summary>FIX(3.072711026)。</summary>
    private const int Fix3072711026 = 25172;

    /// <summary>第一遍奇数部分和 2、6 项的右移位数：CONST_BITS - PASS1_BITS。</summary>
    private const int Pass1Shift = 11;

    /// <summary>第二遍奇数部分和 2、6 项的右移位数：CONST_BITS + PASS1_BITS。</summary>
    private const int Pass2Shift = 15;

    /// <summary>第 2 项：(tmp13, tmp12) 的系数 (c0.541 + c0.765, c0.541)。</summary>
    private static readonly Vector256<short> Even2 = Pair(Fix0541196100 + Fix0765366865, Fix0541196100);

    /// <summary>第 6 项：(tmp13, tmp12) 的系数 (c0.541, c0.541 - c1.847)。</summary>
    private static readonly Vector256<short> Even6 = Pair(Fix0541196100, Fix0541196100 - Fix1847759065);

    /// <summary>第 7 项：(tmp4, tmp5) 的系数。</summary>
    private static readonly Vector256<short> Odd7A = Pair(Fix0298631336 - Fix0899976223 - Fix1961570560 + Fix1175875602, Fix1175875602);

    /// <summary>第 7 项：(tmp6, tmp7) 的系数。</summary>
    private static readonly Vector256<short> Odd7B = Pair(Fix1175875602 - Fix1961570560, Fix1175875602 - Fix0899976223);

    /// <summary>第 5 项：(tmp4, tmp5) 的系数。</summary>
    private static readonly Vector256<short> Odd5A = Pair(Fix1175875602, Fix2053119869 - Fix2562915447 - Fix0390180644 + Fix1175875602);

    /// <summary>第 5 项：(tmp6, tmp7) 的系数。</summary>
    private static readonly Vector256<short> Odd5B = Pair(Fix1175875602 - Fix2562915447, Fix1175875602 - Fix0390180644);

    /// <summary>第 3 项：(tmp4, tmp5) 的系数。</summary>
    private static readonly Vector256<short> Odd3A = Pair(Fix1175875602 - Fix1961570560, Fix1175875602 - Fix2562915447);

    /// <summary>第 3 项：(tmp6, tmp7) 的系数。</summary>
    private static readonly Vector256<short> Odd3B = Pair(Fix3072711026 - Fix2562915447 - Fix1961570560 + Fix1175875602, Fix1175875602);

    /// <summary>第 1 项：(tmp4, tmp5) 的系数。</summary>
    private static readonly Vector256<short> Odd1A = Pair(Fix1175875602 - Fix0899976223, Fix1175875602 - Fix0390180644);

    /// <summary>第 1 项：(tmp6, tmp7) 的系数。</summary>
    private static readonly Vector256<short> Odd1B = Pair(Fix1175875602, Fix1501321110 - Fix0899976223 - Fix0390180644 + Fix1175875602);

    /// <summary>Even2 的 128 位版本。</summary>
    private static readonly Vector128<short> Even2Sse = Even2.GetLower();

    /// <summary>Even6 的 128 位版本。</summary>
    private static readonly Vector128<short> Even6Sse = Even6.GetLower();

    /// <summary>Odd7A 的 128 位版本。</summary>
    private static readonly Vector128<short> Odd7ASse = Odd7A.GetLower();

    /// <summary>Odd7B 的 128 位版本。</summary>
    private static readonly Vector128<short> Odd7BSse = Odd7B.GetLower();

    /// <summary>Odd5A 的 128 位版本。</summary>
    private static readonly Vector128<short> Odd5ASse = Odd5A.GetLower();

    /// <summary>Odd5B 的 128 位版本。</summary>
    private static readonly Vector128<short> Odd5BSse = Odd5B.GetLower();

    /// <summary>Odd3A 的 128 位版本。</summary>
    private static readonly Vector128<short> Odd3ASse = Odd3A.GetLower();

    /// <summary>Odd3B 的 128 位版本。</summary>
    private static readonly Vector128<short> Odd3BSse = Odd3B.GetLower();

    /// <summary>Odd1A 的 128 位版本。</summary>
    private static readonly Vector128<short> Odd1ASse = Odd1A.GetLower();

    /// <summary>Odd1B 的 128 位版本。</summary>
    private static readonly Vector128<short> Odd1BSse = Odd1B.GetLower();

    /// <summary>
    /// 对一个 8×8 样本块做 DCT 和量化，结果按自然顺序写入 <paramref name="coefficients"/>（64 个）。
    /// 返回非零系数的位图（第 i 位对应自然顺序下标 i）。
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Transform(byte* samples, int stride, JpegQuantTable table, short* coefficients, SimdLevel simd) => simd switch
    {
        SimdLevel.Avx2 => TransformAvx2(samples, stride, table, coefficients),
        SimdLevel.Sse41 => TransformSse41(samples, stride, table, coefficients),
        _ => TransformScalar(samples, stride, table, coefficients),
    };

    /// <summary>标量实现，逐行对照原版 C 代码。</summary>
    internal static ulong TransformScalar(byte* samples, int stride, JpegQuantTable table, short* coefficients)
    {
        var data = stackalloc int[64];

        // convsamp：无符号样本减去 CENTERJSAMPLE
        for (var row = 0; row < 8; row++)
        {
            for (var column = 0; column < 8; column++)
            {
                data[row * 8 + column] = samples[row * stride + column] - 128;
            }
        }

        // 第一遍：处理行
        for (var row = 0; row < 8; row++)
        {
            var d = data + row * 8;
            int tmp0 = d[0] + d[7], tmp7 = d[0] - d[7];
            int tmp1 = d[1] + d[6], tmp6 = d[1] - d[6];
            int tmp2 = d[2] + d[5], tmp5 = d[2] - d[5];
            int tmp3 = d[3] + d[4], tmp4 = d[3] - d[4];

            int tmp10 = tmp0 + tmp3, tmp13 = tmp0 - tmp3;
            int tmp11 = tmp1 + tmp2, tmp12 = tmp1 - tmp2;

            d[0] = (short)((tmp10 + tmp11) << 2);
            d[4] = (short)((tmp10 - tmp11) << 2);

            var z1 = (tmp12 + tmp13) * Fix0541196100;
            d[2] = (short)Descale(z1 + tmp13 * Fix0765366865, Pass1Shift);
            d[6] = (short)Descale(z1 + tmp12 * -Fix1847759065, Pass1Shift);

            OddPart(tmp4, tmp5, tmp6, tmp7, out var o7, out var o5, out var o3, out var o1);
            d[7] = (short)Descale(o7, Pass1Shift);
            d[5] = (short)Descale(o5, Pass1Shift);
            d[3] = (short)Descale(o3, Pass1Shift);
            d[1] = (short)Descale(o1, Pass1Shift);
        }

        // 第二遍：处理列，去掉 PASS1_BITS 的放大
        for (var column = 0; column < 8; column++)
        {
            var d = data + column;
            int tmp0 = d[0] + d[56], tmp7 = d[0] - d[56];
            int tmp1 = d[8] + d[48], tmp6 = d[8] - d[48];
            int tmp2 = d[16] + d[40], tmp5 = d[16] - d[40];
            int tmp3 = d[24] + d[32], tmp4 = d[24] - d[32];

            int tmp10 = tmp0 + tmp3, tmp13 = tmp0 - tmp3;
            int tmp11 = tmp1 + tmp2, tmp12 = tmp1 - tmp2;

            d[0] = (short)Descale(tmp10 + tmp11, 2);
            d[32] = (short)Descale(tmp10 - tmp11, 2);

            var z1 = (tmp12 + tmp13) * Fix0541196100;
            d[16] = (short)Descale(z1 + tmp13 * Fix0765366865, Pass2Shift);
            d[48] = (short)Descale(z1 + tmp12 * -Fix1847759065, Pass2Shift);

            OddPart(tmp4, tmp5, tmp6, tmp7, out var o7, out var o5, out var o3, out var o1);
            d[56] = (short)Descale(o7, Pass2Shift);
            d[40] = (short)Descale(o5, Pass2Shift);
            d[24] = (short)Descale(o3, Pass2Shift);
            d[8] = (short)Descale(o1, Pass2Shift);
        }

        // quantize：倒数乘法，符号单独处理
        ulong mask = 0;
        for (var i = 0; i < 64; i++)
        {
            var value = data[i];
            var magnitude = value < 0 ? -value : value;
            var product = (uint)(magnitude + table.Correction[i]) * (uint)table.Reciprocal[i];
            var quotient = (int)(product >> table.Shift[i]);
            var result = value < 0 ? -quotient : quotient;
            coefficients[i] = (short)result;
            if (result != 0)
            {
                mask |= 1UL << i;
            }
        }

        return mask;
    }

    /// <summary>AVX2 实现。</summary>
    private static ulong TransformAvx2(byte* samples, int stride, JpegQuantTable table, short* coefficients)
    {
        // 1. 8×8 字节转置：c0 的低 8 字节是第 0 列（8 行），高 8 字节是第 1 列，依此类推
        var a0 = Sse2.UnpackLow(Load8(samples), Load8(samples + stride));
        var a1 = Sse2.UnpackLow(Load8(samples + stride * 2), Load8(samples + stride * 3));
        var a2 = Sse2.UnpackLow(Load8(samples + stride * 4), Load8(samples + stride * 5));
        var a3 = Sse2.UnpackLow(Load8(samples + stride * 6), Load8(samples + stride * 7));
        var b0 = Sse2.UnpackLow(a0.AsInt16(), a1.AsInt16()).AsInt32();
        var b1 = Sse2.UnpackHigh(a0.AsInt16(), a1.AsInt16()).AsInt32();
        var b2 = Sse2.UnpackLow(a2.AsInt16(), a3.AsInt16()).AsInt32();
        var b3 = Sse2.UnpackHigh(a2.AsInt16(), a3.AsInt16()).AsInt32();
        var c0 = Sse2.UnpackLow(b0, b2).AsByte();
        var c1 = Sse2.UnpackHigh(b0, b2).AsByte();
        var c2 = Sse2.UnpackLow(b1, b3).AsByte();
        var c3 = Sse2.UnpackHigh(b1, b3).AsByte();

        // 2. convsamp：扩展到 32 位并减 128。通道 i 是第 i 行
        var center = Vector256.Create(128);
        var t0 = Avx2.ConvertToVector256Int32(c0) - center;
        var t1 = Avx2.ConvertToVector256Int32(Sse2.ShiftRightLogical128BitLane(c0, 8)) - center;
        var t2 = Avx2.ConvertToVector256Int32(c1) - center;
        var t3 = Avx2.ConvertToVector256Int32(Sse2.ShiftRightLogical128BitLane(c1, 8)) - center;
        var t4 = Avx2.ConvertToVector256Int32(c2) - center;
        var t5 = Avx2.ConvertToVector256Int32(Sse2.ShiftRightLogical128BitLane(c2, 8)) - center;
        var t6 = Avx2.ConvertToVector256Int32(c3) - center;
        var t7 = Avx2.ConvertToVector256Int32(Sse2.ShiftRightLogical128BitLane(c3, 8)) - center;

        // 3. 第一遍（行），结果 t_k 的通道 i 是第 i 行的第 k 个系数
        Pass(ref t0, ref t1, ref t2, ref t3, ref t4, ref t5, ref t6, ref t7, first: true);

        // 4. 转置后第二遍（列），结果 t_m 的通道 k 是自然顺序下标 m * 8 + k
        Transpose(ref t0, ref t1, ref t2, ref t3, ref t4, ref t5, ref t6, ref t7);
        Pass(ref t0, ref t1, ref t2, ref t3, ref t4, ref t5, ref t6, ref t7, first: false);

        // 5. 压成 16 位（每个向量 16 个系数，自然顺序），量化并记录非零位
        var q0 = Quantize(PackRows(t0, t1), table, coefficients, 0);
        var q1 = Quantize(PackRows(t2, t3), table, coefficients, 16);
        var q2 = Quantize(PackRows(t4, t5), table, coefficients, 32);
        var q3 = Quantize(PackRows(t6, t7), table, coefficients, 48);
        var zeros = ZeroBits(q0, q1) | ((ulong)ZeroBits(q2, q3) << 32);
        return ~zeros;
    }

    /// <summary>一遍一维 DCT（8 个通道并行）。<paramref name="first"/> 区分第一遍和第二遍的缩放。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Pass(
        ref Vector256<int> d0, ref Vector256<int> d1, ref Vector256<int> d2, ref Vector256<int> d3,
        ref Vector256<int> d4, ref Vector256<int> d5, ref Vector256<int> d6, ref Vector256<int> d7, bool first)
    {
        var tmp0 = d0 + d7;
        var tmp7 = d0 - d7;
        var tmp1 = d1 + d6;
        var tmp6 = d1 - d6;
        var tmp2 = d2 + d5;
        var tmp5 = d2 - d5;
        var tmp3 = d3 + d4;
        var tmp4 = d3 - d4;

        // 偶数部分
        var tmp10 = tmp0 + tmp3;
        var tmp13 = tmp0 - tmp3;
        var tmp11 = tmp1 + tmp2;
        var tmp12 = tmp1 - tmp2;

        var shift = first ? Pass1Shift : Pass2Shift;
        var round = Vector256.Create(1 << (shift - 1));
        if (first)
        {
            d0 = (tmp10 + tmp11) << 2;
            d4 = (tmp10 - tmp11) << 2;
        }
        else
        {
            d0 = (tmp10 + tmp11 + Vector256.Create(2)) >> 2;
            d4 = (tmp10 - tmp11 + Vector256.Create(2)) >> 2;
        }

        // d2 = z1 + tmp13·c0.765，d6 = z1 - tmp12·c1.847，z1 = (tmp12 + tmp13)·c0.541
        var even = Interleave(tmp13, tmp12);
        d2 = (Avx2.MultiplyAddAdjacent(even, Even2) + round) >> shift;
        d6 = (Avx2.MultiplyAddAdjacent(even, Even6) + round) >> shift;

        // 奇数部分：每项 = tmp4..tmp7 的线性组合（展开原版的 z1..z5）
        var odd45 = Interleave(tmp4, tmp5);
        var odd67 = Interleave(tmp6, tmp7);
        d7 = (Avx2.MultiplyAddAdjacent(odd45, Odd7A) + Avx2.MultiplyAddAdjacent(odd67, Odd7B) + round) >> shift;
        d5 = (Avx2.MultiplyAddAdjacent(odd45, Odd5A) + Avx2.MultiplyAddAdjacent(odd67, Odd5B) + round) >> shift;
        d3 = (Avx2.MultiplyAddAdjacent(odd45, Odd3A) + Avx2.MultiplyAddAdjacent(odd67, Odd3B) + round) >> shift;
        d1 = (Avx2.MultiplyAddAdjacent(odd45, Odd1A) + Avx2.MultiplyAddAdjacent(odd67, Odd1B) + round) >> shift;
    }

    /// <summary>两个 16 位以内的值放进同一个 32 位通道：低 16 位是 <paramref name="low"/>，高 16 位是 <paramref name="high"/>。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<short> Interleave(Vector256<int> low, Vector256<int> high) =>
        Avx2.Blend(low.AsInt16(), (high << 16).AsInt16(), 0b1010_1010);

    /// <summary>
    /// 两行 32 位系数压成一个 16 位向量，保持自然顺序（packssdw 在每个 128 位内交错，再按 64 位重排）。
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<short> PackRows(Vector256<int> first, Vector256<int> second) =>
        Avx2.Permute4x64(Avx2.PackSignedSaturate(first, second).AsInt64(), 0b11_01_10_00).AsInt16();

    /// <summary>量化 16 个系数并写入 <paramref name="offset"/> 起的位置，返回量化结果。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<short> Quantize(Vector256<short> values, JpegQuantTable table, short* coefficients, int offset)
    {
        var magnitude = Avx2.Abs(values) + Avx.LoadVector256(table.Correction16 + offset);
        magnitude = Avx2.MultiplyHigh(magnitude, Avx.LoadVector256(table.Reciprocal16 + offset));
        magnitude = Avx2.MultiplyHigh(magnitude, Avx.LoadVector256(table.Scale16 + offset));
        var result = Avx2.Sign(magnitude.AsInt16(), values);
        Avx.Store(coefficients + offset, result);
        return result;
    }

    /// <summary>32 个系数中为零的位（按自然顺序）。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ZeroBits(Vector256<short> first, Vector256<short> second)
    {
        var bytes = Avx2.PackSignedSaturate(Vector256.Equals(first, Vector256<short>.Zero), Vector256.Equals(second, Vector256<short>.Zero));
        bytes = Avx2.Permute4x64(bytes.AsInt64(), 0b11_01_10_00).AsSByte();
        return (uint)Avx2.MoveMask(bytes);
    }

    /// <summary>SSE4.1 实现。</summary>
    private static ulong TransformSse41(byte* samples, int stride, JpegQuantTable table, short* coefficients)
    {
        // 1. 8×8 字节转置（与 AVX2 相同）：c0 的低 8 字节是第 0 列，高 8 字节是第 1 列，依此类推
        var a0 = Sse2.UnpackLow(Load8(samples), Load8(samples + stride));
        var a1 = Sse2.UnpackLow(Load8(samples + stride * 2), Load8(samples + stride * 3));
        var a2 = Sse2.UnpackLow(Load8(samples + stride * 4), Load8(samples + stride * 5));
        var a3 = Sse2.UnpackLow(Load8(samples + stride * 6), Load8(samples + stride * 7));
        var b0 = Sse2.UnpackLow(a0.AsInt16(), a1.AsInt16()).AsInt32();
        var b1 = Sse2.UnpackHigh(a0.AsInt16(), a1.AsInt16()).AsInt32();
        var b2 = Sse2.UnpackLow(a2.AsInt16(), a3.AsInt16()).AsInt32();
        var b3 = Sse2.UnpackHigh(a2.AsInt16(), a3.AsInt16()).AsInt32();
        var c0 = Sse2.UnpackLow(b0, b2).AsByte();
        var c1 = Sse2.UnpackHigh(b0, b2).AsByte();
        var c2 = Sse2.UnpackLow(b1, b3).AsByte();
        var c3 = Sse2.UnpackHigh(b1, b3).AsByte();

        // 2. convsamp：每列拆成前 4 行（l）和后 4 行（h），扩展到 32 位并减 128
        Widen(c0, out var t0l, out var t0h, out var t1l, out var t1h);
        Widen(c1, out var t2l, out var t2h, out var t3l, out var t3h);
        Widen(c2, out var t4l, out var t4h, out var t5l, out var t5h);
        Widen(c3, out var t6l, out var t6h, out var t7l, out var t7h);

        // 3. 第一遍（行）：前 4 行、后 4 行各一次
        Pass(ref t0l, ref t1l, ref t2l, ref t3l, ref t4l, ref t5l, ref t6l, ref t7l, first: true);
        Pass(ref t0h, ref t1h, ref t2h, ref t3h, ref t4h, ref t5h, ref t6h, ref t7h, first: true);

        // 4. 转置：t_k 的通道是行，转成 e_i 的通道是列号 k（l 为第 0..3 列，h 为第 4..7 列）
        Transpose4(ref t0l, ref t1l, ref t2l, ref t3l);
        Transpose4(ref t0h, ref t1h, ref t2h, ref t3h);
        Transpose4(ref t4l, ref t5l, ref t6l, ref t7l);
        Transpose4(ref t4h, ref t5h, ref t6h, ref t7h);
        var e0l = t0l; var e1l = t1l; var e2l = t2l; var e3l = t3l;
        var e4l = t0h; var e5l = t1h; var e6l = t2h; var e7l = t3h;
        var e0h = t4l; var e1h = t5l; var e2h = t6l; var e3h = t7l;
        var e4h = t4h; var e5h = t5h; var e6h = t6h; var e7h = t7h;

        // 5. 第二遍（列）：第 0..3 列、第 4..7 列各一次，结果 e_m 是第 m 行
        Pass(ref e0l, ref e1l, ref e2l, ref e3l, ref e4l, ref e5l, ref e6l, ref e7l, first: false);
        Pass(ref e0h, ref e1h, ref e2h, ref e3h, ref e4h, ref e5h, ref e6h, ref e7h, first: false);

        // 6. 每行压成 8 个 16 位系数（自然顺序），量化并记录非零位
        var q0 = Quantize(Sse2.PackSignedSaturate(e0l, e0h), table, coefficients, 0);
        var q1 = Quantize(Sse2.PackSignedSaturate(e1l, e1h), table, coefficients, 8);
        var q2 = Quantize(Sse2.PackSignedSaturate(e2l, e2h), table, coefficients, 16);
        var q3 = Quantize(Sse2.PackSignedSaturate(e3l, e3h), table, coefficients, 24);
        var q4 = Quantize(Sse2.PackSignedSaturate(e4l, e4h), table, coefficients, 32);
        var q5 = Quantize(Sse2.PackSignedSaturate(e5l, e5h), table, coefficients, 40);
        var q6 = Quantize(Sse2.PackSignedSaturate(e6l, e6h), table, coefficients, 48);
        var q7 = Quantize(Sse2.PackSignedSaturate(e7l, e7h), table, coefficients, 56);
        var zeros = (ulong)ZeroBits(q0, q1) | ((ulong)ZeroBits(q2, q3) << 16) | ((ulong)ZeroBits(q4, q5) << 32) | ((ulong)ZeroBits(q6, q7) << 48);
        return ~zeros;
    }

    /// <summary>16 字节（两列各 8 行）→ 两列的前 4 行、后 4 行，扩展为 32 位并减 128。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Widen(Vector128<byte> columns, out Vector128<int> firstLow, out Vector128<int> firstHigh, out Vector128<int> secondLow, out Vector128<int> secondHigh)
    {
        var center = Vector128.Create(128);
        firstLow = Sse41.ConvertToVector128Int32(columns) - center;
        firstHigh = Sse41.ConvertToVector128Int32(Sse2.ShiftRightLogical128BitLane(columns, 4)) - center;
        secondLow = Sse41.ConvertToVector128Int32(Sse2.ShiftRightLogical128BitLane(columns, 8)) - center;
        secondHigh = Sse41.ConvertToVector128Int32(Sse2.ShiftRightLogical128BitLane(columns, 12)) - center;
    }

    /// <summary>一遍一维 DCT（4 个通道并行），运算与 256 位版本相同。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Pass(
        ref Vector128<int> d0, ref Vector128<int> d1, ref Vector128<int> d2, ref Vector128<int> d3,
        ref Vector128<int> d4, ref Vector128<int> d5, ref Vector128<int> d6, ref Vector128<int> d7, bool first)
    {
        var tmp0 = d0 + d7;
        var tmp7 = d0 - d7;
        var tmp1 = d1 + d6;
        var tmp6 = d1 - d6;
        var tmp2 = d2 + d5;
        var tmp5 = d2 - d5;
        var tmp3 = d3 + d4;
        var tmp4 = d3 - d4;

        var tmp10 = tmp0 + tmp3;
        var tmp13 = tmp0 - tmp3;
        var tmp11 = tmp1 + tmp2;
        var tmp12 = tmp1 - tmp2;

        var shift = first ? Pass1Shift : Pass2Shift;
        var round = Vector128.Create(1 << (shift - 1));
        if (first)
        {
            d0 = (tmp10 + tmp11) << 2;
            d4 = (tmp10 - tmp11) << 2;
        }
        else
        {
            d0 = (tmp10 + tmp11 + Vector128.Create(2)) >> 2;
            d4 = (tmp10 - tmp11 + Vector128.Create(2)) >> 2;
        }

        var even = Interleave(tmp13, tmp12);
        d2 = (Sse2.MultiplyAddAdjacent(even, Even2Sse) + round) >> shift;
        d6 = (Sse2.MultiplyAddAdjacent(even, Even6Sse) + round) >> shift;

        var odd45 = Interleave(tmp4, tmp5);
        var odd67 = Interleave(tmp6, tmp7);
        d7 = (Sse2.MultiplyAddAdjacent(odd45, Odd7ASse) + Sse2.MultiplyAddAdjacent(odd67, Odd7BSse) + round) >> shift;
        d5 = (Sse2.MultiplyAddAdjacent(odd45, Odd5ASse) + Sse2.MultiplyAddAdjacent(odd67, Odd5BSse) + round) >> shift;
        d3 = (Sse2.MultiplyAddAdjacent(odd45, Odd3ASse) + Sse2.MultiplyAddAdjacent(odd67, Odd3BSse) + round) >> shift;
        d1 = (Sse2.MultiplyAddAdjacent(odd45, Odd1ASse) + Sse2.MultiplyAddAdjacent(odd67, Odd1BSse) + round) >> shift;
    }

    /// <summary>两个 16 位以内的值放进同一个 32 位通道（128 位版本）。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Interleave(Vector128<int> low, Vector128<int> high) =>
        Sse41.Blend(low.AsInt16(), (high << 16).AsInt16(), 0b1010_1010);

    /// <summary>量化一行 8 个系数（128 位版本）。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Quantize(Vector128<short> values, JpegQuantTable table, short* coefficients, int offset)
    {
        var magnitude = Ssse3.Abs(values) + Sse2.LoadVector128(table.Correction16 + offset);
        magnitude = Sse2.MultiplyHigh(magnitude, Sse2.LoadVector128(table.Reciprocal16 + offset));
        magnitude = Sse2.MultiplyHigh(magnitude, Sse2.LoadVector128(table.Scale16 + offset));
        var result = Ssse3.Sign(magnitude.AsInt16(), values);
        Sse2.Store(coefficients + offset, result);
        return result;
    }

    /// <summary>两行 16 个系数中为零的位（128 位版本）。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ZeroBits(Vector128<short> first, Vector128<short> second) =>
        (uint)Sse2.MoveMask(Sse2.PackSignedSaturate(Vector128.Equals(first, Vector128<short>.Zero), Vector128.Equals(second, Vector128<short>.Zero)).AsByte());

    /// <summary>4×4 的 32 位矩阵转置。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose4(ref Vector128<int> r0, ref Vector128<int> r1, ref Vector128<int> r2, ref Vector128<int> r3)
    {
        var t0 = Sse2.UnpackLow(r0, r1).AsInt64();
        var t1 = Sse2.UnpackHigh(r0, r1).AsInt64();
        var t2 = Sse2.UnpackLow(r2, r3).AsInt64();
        var t3 = Sse2.UnpackHigh(r2, r3).AsInt64();
        r0 = Sse2.UnpackLow(t0, t2).AsInt32();
        r1 = Sse2.UnpackHigh(t0, t2).AsInt32();
        r2 = Sse2.UnpackLow(t1, t3).AsInt32();
        r3 = Sse2.UnpackHigh(t1, t3).AsInt32();
    }

    /// <summary>8×8 的 32 位矩阵转置。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose(
        ref Vector256<int> r0, ref Vector256<int> r1, ref Vector256<int> r2, ref Vector256<int> r3,
        ref Vector256<int> r4, ref Vector256<int> r5, ref Vector256<int> r6, ref Vector256<int> r7)
    {
        var t0 = Avx2.UnpackLow(r0, r1).AsInt64();
        var t1 = Avx2.UnpackHigh(r0, r1).AsInt64();
        var t2 = Avx2.UnpackLow(r2, r3).AsInt64();
        var t3 = Avx2.UnpackHigh(r2, r3).AsInt64();
        var t4 = Avx2.UnpackLow(r4, r5).AsInt64();
        var t5 = Avx2.UnpackHigh(r4, r5).AsInt64();
        var t6 = Avx2.UnpackLow(r6, r7).AsInt64();
        var t7 = Avx2.UnpackHigh(r6, r7).AsInt64();

        var u0 = Avx2.UnpackLow(t0, t2).AsInt32();
        var u1 = Avx2.UnpackHigh(t0, t2).AsInt32();
        var u2 = Avx2.UnpackLow(t1, t3).AsInt32();
        var u3 = Avx2.UnpackHigh(t1, t3).AsInt32();
        var u4 = Avx2.UnpackLow(t4, t6).AsInt32();
        var u5 = Avx2.UnpackHigh(t4, t6).AsInt32();
        var u6 = Avx2.UnpackLow(t5, t7).AsInt32();
        var u7 = Avx2.UnpackHigh(t5, t7).AsInt32();

        r0 = Avx2.Permute2x128(u0, u4, 0x20);
        r1 = Avx2.Permute2x128(u1, u5, 0x20);
        r2 = Avx2.Permute2x128(u2, u6, 0x20);
        r3 = Avx2.Permute2x128(u3, u7, 0x20);
        r4 = Avx2.Permute2x128(u0, u4, 0x31);
        r5 = Avx2.Permute2x128(u1, u5, 0x31);
        r6 = Avx2.Permute2x128(u2, u6, 0x31);
        r7 = Avx2.Permute2x128(u3, u7, 0x31);
    }

    /// <summary>奇数部分（LL&amp;M 图 8），返回第 7、5、3、1 项的未舍入值。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void OddPart(int tmp4, int tmp5, int tmp6, int tmp7, out int out7, out int out5, out int out3, out int out1)
    {
        var z1 = tmp4 + tmp7;
        var z2 = tmp5 + tmp6;
        var z3 = tmp4 + tmp6;
        var z4 = tmp5 + tmp7;
        var z5 = (z3 + z4) * Fix1175875602;

        tmp4 *= Fix0298631336;
        tmp5 *= Fix2053119869;
        tmp6 *= Fix3072711026;
        tmp7 *= Fix1501321110;
        z1 *= -Fix0899976223;
        z2 *= -Fix2562915447;
        z3 *= -Fix1961570560;
        z4 *= -Fix0390180644;

        z3 += z5;
        z4 += z5;

        out7 = tmp4 + z1 + z3;
        out5 = tmp5 + z2 + z4;
        out3 = tmp6 + z2 + z3;
        out1 = tmp7 + z1 + z4;
    }

    /// <summary>DESCALE：加上一半后算术右移（四舍五入）。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Descale(int value, int shift) => (value + (1 << (shift - 1))) >> shift;

    /// <summary>16 位系数对 (a, b) 重复填满 256 位，用于 vpmaddwd。</summary>
    private static Vector256<short> Pair(int first, int second) =>
        Vector256.Create((int)((ushort)(short)first | ((uint)(ushort)(short)second << 16))).AsInt16();

    /// <summary>读 8 个字节到 128 位的低半部分。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Load8(byte* source) => Vector128.CreateScalarUnsafe(*(ulong*)source).AsByte();
}
