using System.Runtime.CompilerServices;

namespace LumineDesk.Platform.Windows.Imaging.Jpeg;

/// <summary>
/// libjpeg 的固定表：标准量化表（jcparam.c）、Z 字形顺序（jutils.c 的 jpeg_natural_order）、
/// 标准 Huffman 表（jstdhuff.c，JPEG 标准附录 K.3）。
/// </summary>
internal static unsafe class JpegTables
{
    /// <summary>标准亮度量化表，自然顺序（行优先）。</summary>
    public static ReadOnlySpan<byte> LuminanceQuant =>
    [
        16, 11, 10, 16, 24, 40, 51, 61,
        12, 12, 14, 19, 26, 58, 60, 55,
        14, 13, 16, 24, 40, 57, 69, 56,
        14, 17, 22, 29, 51, 87, 80, 62,
        18, 22, 37, 56, 68, 109, 103, 77,
        24, 35, 55, 64, 81, 104, 113, 92,
        49, 64, 78, 87, 103, 121, 120, 101,
        72, 92, 95, 98, 112, 100, 103, 99,
    ];

    /// <summary>标准色度量化表，自然顺序。</summary>
    public static ReadOnlySpan<byte> ChrominanceQuant =>
    [
        17, 18, 24, 47, 99, 99, 99, 99,
        18, 21, 26, 66, 99, 99, 99, 99,
        24, 26, 56, 99, 99, 99, 99, 99,
        47, 66, 99, 99, 99, 99, 99, 99,
        99, 99, 99, 99, 99, 99, 99, 99,
        99, 99, 99, 99, 99, 99, 99, 99,
        99, 99, 99, 99, 99, 99, 99, 99,
        99, 99, 99, 99, 99, 99, 99, 99,
    ];

    /// <summary>亮度 DC 表：码长 1..16 的码字个数。</summary>
    public static readonly byte[] DcLuminanceBits = [0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>亮度 DC 表的符号。</summary>
    public static readonly byte[] DcLuminanceValues = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];

    /// <summary>色度 DC 表：码长 1..16 的码字个数。</summary>
    public static readonly byte[] DcChrominanceBits = [0, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0];

    /// <summary>色度 DC 表的符号。</summary>
    public static readonly byte[] DcChrominanceValues = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];

    /// <summary>亮度 AC 表：码长 1..16 的码字个数。</summary>
    public static readonly byte[] AcLuminanceBits = [0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 0x7d];

    /// <summary>亮度 AC 表的符号。</summary>
    public static readonly byte[] AcLuminanceValues =
    [
        0x01, 0x02, 0x03, 0x00, 0x04, 0x11, 0x05, 0x12,
        0x21, 0x31, 0x41, 0x06, 0x13, 0x51, 0x61, 0x07,
        0x22, 0x71, 0x14, 0x32, 0x81, 0x91, 0xa1, 0x08,
        0x23, 0x42, 0xb1, 0xc1, 0x15, 0x52, 0xd1, 0xf0,
        0x24, 0x33, 0x62, 0x72, 0x82, 0x09, 0x0a, 0x16,
        0x17, 0x18, 0x19, 0x1a, 0x25, 0x26, 0x27, 0x28,
        0x29, 0x2a, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39,
        0x3a, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49,
        0x4a, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59,
        0x5a, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69,
        0x6a, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79,
        0x7a, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89,
        0x8a, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98,
        0x99, 0x9a, 0xa2, 0xa3, 0xa4, 0xa5, 0xa6, 0xa7,
        0xa8, 0xa9, 0xaa, 0xb2, 0xb3, 0xb4, 0xb5, 0xb6,
        0xb7, 0xb8, 0xb9, 0xba, 0xc2, 0xc3, 0xc4, 0xc5,
        0xc6, 0xc7, 0xc8, 0xc9, 0xca, 0xd2, 0xd3, 0xd4,
        0xd5, 0xd6, 0xd7, 0xd8, 0xd9, 0xda, 0xe1, 0xe2,
        0xe3, 0xe4, 0xe5, 0xe6, 0xe7, 0xe8, 0xe9, 0xea,
        0xf1, 0xf2, 0xf3, 0xf4, 0xf5, 0xf6, 0xf7, 0xf8,
        0xf9, 0xfa,
    ];

    /// <summary>色度 AC 表：码长 1..16 的码字个数。</summary>
    public static readonly byte[] AcChrominanceBits = [0, 2, 1, 2, 4, 4, 3, 4, 7, 5, 4, 4, 0, 1, 2, 0x77];

    /// <summary>色度 AC 表的符号。</summary>
    public static readonly byte[] AcChrominanceValues =
    [
        0x00, 0x01, 0x02, 0x03, 0x11, 0x04, 0x05, 0x21,
        0x31, 0x06, 0x12, 0x41, 0x51, 0x07, 0x61, 0x71,
        0x13, 0x22, 0x32, 0x81, 0x08, 0x14, 0x42, 0x91,
        0xa1, 0xb1, 0xc1, 0x09, 0x23, 0x33, 0x52, 0xf0,
        0x15, 0x62, 0x72, 0xd1, 0x0a, 0x16, 0x24, 0x34,
        0xe1, 0x25, 0xf1, 0x17, 0x18, 0x19, 0x1a, 0x26,
        0x27, 0x28, 0x29, 0x2a, 0x35, 0x36, 0x37, 0x38,
        0x39, 0x3a, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48,
        0x49, 0x4a, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58,
        0x59, 0x5a, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68,
        0x69, 0x6a, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78,
        0x79, 0x7a, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87,
        0x88, 0x89, 0x8a, 0x92, 0x93, 0x94, 0x95, 0x96,
        0x97, 0x98, 0x99, 0x9a, 0xa2, 0xa3, 0xa4, 0xa5,
        0xa6, 0xa7, 0xa8, 0xa9, 0xaa, 0xb2, 0xb3, 0xb4,
        0xb5, 0xb6, 0xb7, 0xb8, 0xb9, 0xba, 0xc2, 0xc3,
        0xc4, 0xc5, 0xc6, 0xc7, 0xc8, 0xc9, 0xca, 0xd2,
        0xd3, 0xd4, 0xd5, 0xd6, 0xd7, 0xd8, 0xd9, 0xda,
        0xe2, 0xe3, 0xe4, 0xe5, 0xe6, 0xe7, 0xe8, 0xe9,
        0xea, 0xf2, 0xf3, 0xf4, 0xf5, 0xf6, 0xf7, 0xf8,
        0xf9, 0xfa,
    ];

    /// <summary>Z 字形序号 → 自然顺序下标（jpeg_natural_order），固定地址。</summary>
    private static readonly byte[] NaturalOrderArray = BuildNaturalOrder();

    /// <summary>
    /// 把自然顺序的非零位图（每行一个字节）转成 Z 字形顺序的位图：
    /// 第 r 行的字节值 b 查 <c>[r * 256 + b]</c>，各行结果按位或。固定地址。
    /// </summary>
    private static readonly ulong[] ZigzagMaskArray = BuildZigzagMasks();

    /// <summary>de Bruijn 序列 B(2, 6)：最低位为 1 的数 2^i 乘以它后，高 6 位对每个 i 各不相同。</summary>
    public const ulong DeBruijnMultiplier = 0x03F79D71B4CB0A89UL;

    /// <summary>(2^i × <see cref="DeBruijnMultiplier"/>) &gt;&gt; 58 → i 的查找表，固定地址。</summary>
    private static readonly byte[] DeBruijnArray = BuildDeBruijn();

    /// <summary>de Bruijn 查找表（见 <see cref="DeBruijnArray"/>）。</summary>
    public static byte* DeBruijn => (byte*)Unsafe.AsPointer(ref DeBruijnArray[0]);

    /// <summary>Z 字形序号 → 自然顺序下标。</summary>
    public static byte* NaturalOrder => (byte*)Unsafe.AsPointer(ref NaturalOrderArray[0]);

    /// <summary>自然顺序位图 → Z 字形位图的查找表。</summary>
    public static ulong* ZigzagMasks => (ulong*)Unsafe.AsPointer(ref ZigzagMaskArray[0]);

    /// <summary>Z 字形序号 → 自然顺序下标（托管数组形式）。</summary>
    public static ReadOnlySpan<byte> NaturalOrderSpan => NaturalOrderArray;

    /// <summary>jpeg_quality_scaling：质量 1..100 换算为量化表的百分比缩放。</summary>
    public static int QualityScaling(int quality)
    {
        quality = Math.Clamp(quality, 1, 100);
        return quality < 50 ? 5000 / quality : 200 - quality * 2;
    }

    /// <summary>
    /// jpeg_add_quant_table：按缩放比例生成量化表，限制在 1..255（force_baseline = TRUE）。自然顺序。
    /// </summary>
    public static ushort[] ScaleQuantTable(ReadOnlySpan<byte> basic, int scale)
    {
        var table = new ushort[64];
        for (var i = 0; i < 64; i++)
        {
            var value = (basic[i] * (long)scale + 50) / 100;
            table[i] = (ushort)Math.Clamp(value, 1, 255);
        }

        return table;
    }

    /// <summary>按对角线生成 Z 字形顺序：奇数对角线从右上往左下，偶数对角线从左下往右上。</summary>
    private static byte[] BuildNaturalOrder()
    {
        var order = GC.AllocateArray<byte>(64, pinned: true);
        var k = 0;
        for (var sum = 0; sum < 15; sum++)
        {
            var low = Math.Max(0, sum - 7);
            var high = Math.Min(sum, 7);
            if (sum % 2 == 1)
            {
                for (var row = low; row <= high; row++)
                {
                    order[k++] = (byte)(row * 8 + (sum - row));
                }
            }
            else
            {
                for (var row = high; row >= low; row--)
                {
                    order[k++] = (byte)(row * 8 + (sum - row));
                }
            }
        }

        return order;
    }

    /// <summary>生成 de Bruijn 查找表。</summary>
    private static byte[] BuildDeBruijn()
    {
        var table = GC.AllocateArray<byte>(64, pinned: true);
        for (var i = 0; i < 64; i++)
        {
            table[(int)((DeBruijnMultiplier << i) >> 58)] = (byte)i;
        }

        return table;
    }

    /// <summary>生成位图转换表。</summary>
    private static ulong[] BuildZigzagMasks()
    {
        var zigzagOf = new int[64];
        for (var k = 0; k < 64; k++)
        {
            zigzagOf[NaturalOrderArray[k]] = k;
        }

        var masks = GC.AllocateArray<ulong>(8 * 256, pinned: true);
        for (var row = 0; row < 8; row++)
        {
            for (var bits = 0; bits < 256; bits++)
            {
                ulong mask = 0;
                for (var column = 0; column < 8; column++)
                {
                    if ((bits & (1 << column)) != 0)
                    {
                        mask |= 1UL << zigzagOf[row * 8 + column];
                    }
                }

                masks[row * 256 + bits] = mask;
            }
        }

        return masks;
    }
}
