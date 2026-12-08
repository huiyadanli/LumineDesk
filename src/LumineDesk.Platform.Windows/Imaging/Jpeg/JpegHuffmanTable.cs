using System.Numerics;
using System.Runtime.CompilerServices;

namespace LumineDesk.Platform.Windows.Imaging.Jpeg;

/// <summary>
/// 编码用的 Huffman 表（jchuff.c 的 jpeg_make_c_derived_tbl）：按码长依次分配范式码字。
/// 每个符号存成一个整数：高位是码字，低 5 位是码长。
/// <para>
/// 另外预先算好“符号码字 + 数值位”的组合表，按（零游程, 系数值）直接查到要写的全部位和总长度，
/// 省掉逐个系数求符号、位数和掩码。组合后最长 26 位（AC）或 22 位（DC），左移 5 位后仍在 32 位内。
/// </para>
/// </summary>
internal sealed unsafe class JpegHuffmanTable
{
    /// <summary>AC 系数绝对值的上限（libjpeg 的 MAX_COEF_BITS = 10）。</summary>
    public const int MaxAcMagnitude = 1023;

    /// <summary>DC 差值绝对值的上限（11 位）。</summary>
    public const int MaxDcMagnitude = 2047;

    /// <summary>组合表中每个零游程占的项数（AC）。</summary>
    public const int AcRunStride = 2048;

    /// <summary>组合表中 DC 差值 0 的位置。</summary>
    public const int DcOffset = 2048;

    /// <summary>组合表中 AC 值 0 的位置（每个零游程内）。</summary>
    public const int AcOffset = 1024;

    /// <summary>标准亮度 DC 表。</summary>
    public static readonly JpegHuffmanTable LuminanceDc = new(JpegTables.DcLuminanceBits, JpegTables.DcLuminanceValues, isAc: false);

    /// <summary>标准亮度 AC 表。</summary>
    public static readonly JpegHuffmanTable LuminanceAc = new(JpegTables.AcLuminanceBits, JpegTables.AcLuminanceValues, isAc: true);

    /// <summary>标准色度 DC 表。</summary>
    public static readonly JpegHuffmanTable ChrominanceDc = new(JpegTables.DcChrominanceBits, JpegTables.DcChrominanceValues, isAc: false);

    /// <summary>标准色度 AC 表。</summary>
    public static readonly JpegHuffmanTable ChrominanceAc = new(JpegTables.AcChrominanceBits, JpegTables.AcChrominanceValues, isAc: true);

    /// <summary>码字和码长，固定地址，按符号索引。</summary>
    private readonly uint[] _entries = GC.AllocateArray<uint>(256, pinned: true);

    /// <summary>组合表，固定地址。</summary>
    private readonly uint[] _valueEntries;

    /// <summary>由码长计数和符号列表生成码字和组合表。</summary>
    /// <param name="bits">码长 1..16 的码字个数（16 项）。</param>
    /// <param name="values">按码长排列的符号。</param>
    /// <param name="isAc">是否是 AC 表（决定组合表的布局）。</param>
    public JpegHuffmanTable(byte[] bits, byte[] values, bool isAc)
    {
        Bits = bits;
        Values = values;
        var code = 0u;
        var index = 0;
        for (var length = 1; length <= 16; length++)
        {
            for (var i = 0; i < bits[length - 1]; i++)
            {
                _entries[values[index++]] = (code << 5) | (uint)length;
                code++;
            }

            code <<= 1;
        }

        Entries = (uint*)Unsafe.AsPointer(ref _entries[0]);

        if (isAc)
        {
            _valueEntries = GC.AllocateArray<uint>(16 * AcRunStride, pinned: true);
            for (var run = 0; run < 16; run++)
            {
                for (var value = -MaxAcMagnitude; value <= MaxAcMagnitude; value++)
                {
                    if (value != 0)
                    {
                        _valueEntries[run * AcRunStride + AcOffset + value] = Combine(run << 4, value);
                    }
                }
            }
        }
        else
        {
            _valueEntries = GC.AllocateArray<uint>(2 * DcOffset, pinned: true);
            for (var value = -MaxDcMagnitude; value <= MaxDcMagnitude; value++)
            {
                _valueEntries[DcOffset + value] = Combine(0, value);
            }
        }

        ValueEntries = (uint*)Unsafe.AsPointer(ref _valueEntries[0]);
    }

    /// <summary>码长 1..16 的码字个数（写入 DHT）。</summary>
    public byte[] Bits { get; }

    /// <summary>符号列表（写入 DHT）。</summary>
    public byte[] Values { get; }

    /// <summary>按符号索引的码字（高位）和码长（低 5 位）。</summary>
    public uint* Entries { get; }

    /// <summary>
    /// 组合表：高位是“符号码字 + 数值位”，低 5 位是总长度。
    /// AC 按 <c>run * AcRunStride + AcOffset + value</c> 索引，DC 按 <c>DcOffset + value</c> 索引。
    /// </summary>
    public uint* ValueEntries { get; }

    /// <summary>
    /// 一个（游程, 值）的全部位：符号码字后接数值位，负数写其绝对值的反码（value - 1 的低位）。
    /// </summary>
    private uint Combine(int run, int value)
    {
        var magnitude = Math.Abs(value);
        var size = 32 - BitOperations.LeadingZeroCount((uint)magnitude);
        var entry = _entries[run | size];
        var bits = (uint)(value < 0 ? value - 1 : value) & ((1u << size) - 1);
        var combined = ((entry >> 5) << size) | bits;
        return (combined << 5) | ((entry & 31) + (uint)size);
    }
}
