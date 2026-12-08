using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace LumineDesk.Platform.Windows.Imaging.Jpeg;

/// <summary>
/// 熵编码数据的写位器（libjpeg-turbo jchuff.c 的 put_buffer / free_bits 方案）：
/// 64 位缓冲，高位在前；写满 64 位时一次写出 8 字节，其中有 0xFF 时逐字节写并在其后补 0x00。
/// 结束时用 1 填满最后一个字节。
/// <para>
/// 写入 size 位的步骤（热路径在 <see cref="JpegHuffmanEncoder"/> 中按局部变量展开，避免按引用传参使变量留在内存）：
/// free -= size；free 仍不小于 0 时 buffer = (buffer &lt;&lt; size) | code；
/// 否则用 code 的高位把缓冲补满 64 位写出（<see cref="WriteWord"/>），free += 64，buffer = code（只有低 -free 位有效）。
/// 调用方保证输出缓冲区足够（见 <see cref="JpegEncoder"/> 按 MCU 行预留空间）。
/// </para>
/// </summary>
internal unsafe struct JpegBitWriter
{
    /// <summary>位缓冲；有效位是低 64 - <see cref="Free"/> 位，更高的位是已写出的旧数据。</summary>
    public ulong Buffer;

    /// <summary>缓冲中的空闲位数（0..64）。</summary>
    public int Free;

    /// <summary>下一个输出字节的位置。</summary>
    public byte* Position;

    /// <summary>从 <paramref name="position"/> 开始写的空写位器。</summary>
    public JpegBitWriter(byte* position)
    {
        Buffer = 0;
        Free = 64;
        Position = position;
    }

    /// <summary>写入 <paramref name="size"/> 位（1..32，<paramref name="code"/> 不含更高的位）。非热路径用。</summary>
    public void Put(ulong code, int size)
    {
        Free -= size;
        if (Free >= 0)
        {
            Buffer = (Buffer << size) | code;
            return;
        }

        Position = WriteWord(Position, (Buffer << (size + Free)) | (code >> -Free));
        Free += 64;
        Buffer = code;
    }

    /// <summary>写出 64 位（高位在前），返回新的位置。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte* WriteWord(byte* position, ulong word)
    {
        // 8 个字节中没有 0xFF（~word 中没有 0 字节）时直接写出
        if (((~word - 0x0101010101010101UL) & word & 0x8080808080808080UL) == 0)
        {
            *(ulong*)position = BinaryPrimitives.ReverseEndianness(word);
            return position + 8;
        }

        return WriteStuffed(position, word);
    }

    /// <summary>写出剩余的位，最后一个字节的空位填 1。</summary>
    public void Flush()
    {
        var bits = 64 - Free;
        while (bits >= 8)
        {
            bits -= 8;
            Position = WriteByte(Position, (byte)(Buffer >> bits));
        }

        if (bits > 0)
        {
            Position = WriteByte(Position, (byte)((Buffer << (8 - bits)) | (0xFFu >> bits)));
        }

        Buffer = 0;
        Free = 64;
    }

    /// <summary>
    /// 逐字节写出 8 字节，0xFF 后补 0x00，返回新的位置。
    /// 内联而不是单独调用：编码循环里只要有调用，跨调用存活的局部变量就只能用被调用方保存的寄存器，会被挤到栈上。
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte* WriteStuffed(byte* position, ulong word)
    {
        for (var shift = 56; shift >= 0; shift -= 8)
        {
            position = WriteByte(position, (byte)(word >> shift));
        }

        return position;
    }

    /// <summary>写一个字节，0xFF 后补 0x00，返回新的位置。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte* WriteByte(byte* position, byte value)
    {
        *position++ = value;
        if (value == 0xFF)
        {
            *position++ = 0;
        }

        return position;
    }
}
