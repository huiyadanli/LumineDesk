using System.Numerics;
using System.Runtime.CompilerServices;

namespace LumineDesk.Platform.Windows.Imaging.Jpeg;

/// <summary>
/// 量化表及 libjpeg-turbo 的倒数除法参数（jcdctmgr.c 的 compute_reciprocal）。
/// ISLOW DCT 的输出放大了 8 倍，所以除数是量化值乘 8。
/// 量化结果 = sign(x) * (((|x| + 修正) * 倒数) >> 移位)，与 libjpeg-turbo 的 C 实现和 SIMD 实现结果相同。
/// <para>
/// 16 位 SIMD 实现（libjpeg-turbo 的 jquanti-avx2）把右移 r 位拆成两次无符号高位乘法：
/// 先乘倒数取高 16 位（右移 16），再乘 2^(32-r) 取高 16 位（右移 r-16）。
/// 两次向下取整等于一次 floor(P / 2^r)，结果与 C 实现相同。
/// </para>
/// </summary>
internal sealed unsafe class JpegQuantTable
{
    /// <summary>倒数、修正、移位各 64 项，自然顺序，固定地址。</summary>
    private readonly int[] _divisors = GC.AllocateArray<int>(64 * 3, pinned: true);

    /// <summary>16 位的倒数、修正、缩放各 64 项，自然顺序，固定地址。</summary>
    private readonly ushort[] _divisors16 = GC.AllocateArray<ushort>(64 * 3, pinned: true);

    /// <summary>由量化值（自然顺序）计算除法参数。</summary>
    public JpegQuantTable(ushort[] values)
    {
        Values = values;
        for (var i = 0; i < 64; i++)
        {
            ComputeReciprocal(values[i] << 3, out _divisors[i], out _divisors[64 + i], out _divisors[128 + i]);
            _divisors16[i] = (ushort)_divisors[i];
            _divisors16[64 + i] = (ushort)_divisors[64 + i];
            _divisors16[128 + i] = (ushort)(1 << (32 - _divisors[128 + i]));
        }

        Reciprocal = (int*)Unsafe.AsPointer(ref _divisors[0]);
        Correction = Reciprocal + 64;
        Shift = Reciprocal + 128;
        Reciprocal16 = (ushort*)Unsafe.AsPointer(ref _divisors16[0]);
        Correction16 = Reciprocal16 + 64;
        Scale16 = Reciprocal16 + 128;
    }

    /// <summary>量化值，自然顺序（写入 DQT 时按 Z 字形顺序输出）。</summary>
    public ushort[] Values { get; }

    /// <summary>倒数（无符号 16 位）。</summary>
    public int* Reciprocal { get; }

    /// <summary>修正值（含四舍五入）。</summary>
    public int* Correction { get; }

    /// <summary>乘积的总右移位数。</summary>
    public int* Shift { get; }

    /// <summary>倒数（16 位，SIMD 用）。</summary>
    public ushort* Reciprocal16 { get; }

    /// <summary>修正值（16 位，SIMD 用）。</summary>
    public ushort* Correction16 { get; }

    /// <summary>第二次高位乘法的缩放值 2^(32 - 移位)（SIMD 用）。</summary>
    public ushort* Scale16 { get; }

    /// <summary>
    /// compute_reciprocal：r = 16 + floor(log2(除数))，倒数 = 2^r / 除数，按余数调整倒数或修正值。
    /// 原版把移位存成 r - 16，使用时再加 16；这里直接存 r。
    /// </summary>
    private static void ComputeReciprocal(int divisor, out int reciprocal, out int correction, out int shift)
    {
        var b = 31 - BitOperations.LeadingZeroCount((uint)divisor);
        var r = 16 + b;
        var fq = (1UL << r) / (ulong)divisor;
        var fr = (1UL << r) % (ulong)divisor;
        var c = divisor / 2;
        if (fr == 0)
        {
            // 除数是 2 的幂：倒数多一位，减半并少移一位
            fq >>= 1;
            r--;
        }
        else if (fr <= (ulong)(divisor / 2))
        {
            c++;
        }
        else
        {
            fq++;
        }

        reciprocal = (int)(ushort)fq;
        correction = (int)(ushort)c;
        shift = r;
    }
}
