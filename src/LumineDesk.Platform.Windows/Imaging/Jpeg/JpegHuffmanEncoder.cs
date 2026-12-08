using System.Numerics;
using System.Runtime.CompilerServices;

namespace LumineDesk.Platform.Windows.Imaging.Jpeg;

/// <summary>
/// 一个块的 Huffman 编码（jchuff.c 的 encode_one_block）：DC 差值，然后按 Z 字形顺序编码 AC 的
/// （零游程, 位数）符号和数值位，游程超过 15 时插入 ZRL（0xF0），末尾是零时写 EOB（0x00）。
/// 用非零位图跳过零系数，只在非零系数上循环；每个系数从组合表一次查到全部位（见 <see cref="JpegHuffmanTable.ValueEntries"/>）。
/// <para>
/// 写位器的三个状态在方法开始时读进局部变量、结束时写回，写位步骤在各处直接展开（见 <see cref="JpegBitWriter"/>），
/// 让它们在循环中留在寄存器里。
/// </para>
/// </summary>
internal static unsafe class JpegHuffmanEncoder
{
    /// <summary>编码一个量化后的块（系数为自然顺序）。</summary>
    /// <param name="writer">写位器。</param>
    /// <param name="coefficients">64 个系数，自然顺序。</param>
    /// <param name="nonzero">非零位图，自然顺序。</param>
    /// <param name="lastDc">该分量上一个块的 DC，编码后更新。</param>
    /// <param name="dc">DC 表。</param>
    /// <param name="ac">AC 表。</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void EncodeBlock(ref JpegBitWriter writer, short* coefficients, ulong nonzero, ref int lastDc, JpegHuffmanTable dc, JpegHuffmanTable ac)
    {
        var buffer = writer.Buffer;
        var free = writer.Free;
        var position = writer.Position;
        ulong code;
        int size;

        // DC：与上一块的差值
        int value = coefficients[0];
        var difference = value - lastDc;
        lastDc = value;
        if ((uint)(difference + JpegHuffmanTable.MaxDcMagnitude) <= 2 * JpegHuffmanTable.MaxDcMagnitude)
        {
            var entry = dc.ValueEntries[JpegHuffmanTable.DcOffset + difference];
            code = entry >> 5;
            size = (int)(entry & 31);
        }
        else
        {
            var packed = Generic(dc.Entries, 0, difference);
            code = packed >> 6;
            size = (int)(packed & 63);
        }

        free -= size;
        if (free >= 0)
        {
            buffer = (buffer << size) | code;
        }
        else
        {
            position = JpegBitWriter.WriteWord(position, (buffer << (size + free)) | (code >> -free));
            free += 64;
            buffer = code;
        }

        // 自然顺序位图 → Z 字形位图
        var masks = JpegTables.ZigzagMasks;
        var zigzag = masks[(int)(nonzero & 0xFF)]
            | masks[256 + (int)((nonzero >> 8) & 0xFF)]
            | masks[512 + (int)((nonzero >> 16) & 0xFF)]
            | masks[768 + (int)((nonzero >> 24) & 0xFF)]
            | masks[1024 + (int)((nonzero >> 32) & 0xFF)]
            | masks[1280 + (int)((nonzero >> 40) & 0xFF)]
            | masks[1536 + (int)((nonzero >> 48) & 0xFF)]
            | masks[1792 + (int)(nonzero >> 56)];

        // 逐个取出最低的非零位（blsr 清除，循环依赖链只有 1 个周期），零游程 = 位置差 - 1
        zigzag &= ~1UL;
        var deBruijn = JpegTables.DeBruijn;
        var natural = JpegTables.NaturalOrder;
        var acValues = ac.ValueEntries + JpegHuffmanTable.AcOffset;
        var index = 0;
        while (zigzag != 0)
        {
            var k = LowestBitIndex(zigzag, deBruijn);
            zigzag &= zigzag - 1;
            var run = k - index - 1;
            index = k;
            while (run > 15)
            {
                // ZRL：16 个零（较少出现）
                var zrl = ac.Entries[0xF0];
                code = zrl >> 5;
                size = (int)(zrl & 31);
                free -= size;
                if (free >= 0)
                {
                    buffer = (buffer << size) | code;
                }
                else
                {
                    position = JpegBitWriter.WriteWord(position, (buffer << (size + free)) | (code >> -free));
                    free += 64;
                    buffer = code;
                }

                run -= 16;
            }

            int coefficient = coefficients[natural[index]];
            if ((uint)(coefficient + JpegHuffmanTable.MaxAcMagnitude) <= 2 * JpegHuffmanTable.MaxAcMagnitude)
            {
                var entry = acValues[run * JpegHuffmanTable.AcRunStride + coefficient];
                code = entry >> 5;
                size = (int)(entry & 31);
            }
            else
            {
                // 超出 10 位的系数（libjpeg 会报错），按通用方法编码
                var packed = Generic(ac.Entries, run << 4, coefficient);
                code = packed >> 6;
                size = (int)(packed & 63);
            }

            free -= size;
            if (free >= 0)
            {
                buffer = (buffer << size) | code;
            }
            else
            {
                position = JpegBitWriter.WriteWord(position, (buffer << (size + free)) | (code >> -free));
                free += 64;
                buffer = code;
            }
        }

        if (index != 63)
        {
            // EOB
            var eob = ac.Entries[0];
            code = eob >> 5;
            size = (int)(eob & 31);
            free -= size;
            if (free >= 0)
            {
                buffer = (buffer << size) | code;
            }
            else
            {
                position = JpegBitWriter.WriteWord(position, (buffer << (size + free)) | (code >> -free));
                free += 64;
                buffer = code;
            }
        }

        writer.Buffer = buffer;
        writer.Free = free;
        writer.Position = position;
    }

    /// <summary>
    /// 最低的 1 位的序号（<paramref name="bits"/> 不为 0）。
    /// <para>
    /// 有 BMI1 时用 tzcnt。没有 BMI1 的 CPU（也就是不支持 AVX2 的 CPU）上，TrailingZeroCount 编译成 bsf，
    /// 而 bsf 在输入为 0 时保留目标寄存器原值，所以要等目标寄存器的旧值算完；JIT 给它分配的寄存器
    /// 恰好是上一轮查表用过的，结果每一轮都要等上一轮的三次查表，循环无法重叠，Huffman 编码慢一倍。
    /// 这时改用 de Bruijn 乘法查表，只依赖 <paramref name="bits"/> 本身。
    /// </para>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int LowestBitIndex(ulong bits, byte* deBruijn)
    {
        if (System.Runtime.Intrinsics.X86.Bmi1.X64.IsSupported)
        {
            return BitOperations.TrailingZeroCount(bits);
        }

        return LowestBitIndexDeBruijn(bits, deBruijn);
    }

    /// <summary>de Bruijn 方法求最低的 1 位的序号：bits &amp; -bits 只留最低位，乘以 de Bruijn 序列后取高 6 位查表。</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int LowestBitIndexDeBruijn(ulong bits, byte* deBruijn) =>
        deBruijn[(int)(((bits & (0 - bits)) * JpegTables.DeBruijnMultiplier) >> 58)];

    /// <summary>
    /// 编码一个补齐用的空块（jccoefct.c 在右边缘和下边缘生成的 dummy block）：
    /// DC 等于前一个块，所以差值为 0；AC 全为 0，只有 EOB。
    /// </summary>
    public static void EncodeEmptyBlock(ref JpegBitWriter writer, JpegHuffmanTable dc, JpegHuffmanTable ac)
    {
        var dcZero = dc.Entries[0];
        var eob = ac.Entries[0];
        var code = ((ulong)(dcZero >> 5) << (int)(eob & 31)) | (eob >> 5);
        writer.Put(code, (int)(dcZero & 31) + (int)(eob & 31));
    }

    /// <summary>
    /// 通用编码：（游程, 位数）符号码字后接数值位，负数写其绝对值的反码（value - 1 的低位）。
    /// 返回 (全部位 &lt;&lt; 6) | 总长度。只用于组合表范围外的值；内联以免循环中出现调用（见 <see cref="JpegBitWriter"/>）。
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Generic(uint* entries, int run, int value)
    {
        var magnitude = Math.Abs(value);
        var bits = 32 - BitOperations.LeadingZeroCount((uint)magnitude);
        var entry = entries[run | bits];
        var low = (uint)(value < 0 ? value - 1 : value) & ((1u << bits) - 1);
        var code = ((ulong)(entry >> 5) << bits) | low;
        return (code << 6) | ((entry & 31) + (uint)bits);
    }
}
