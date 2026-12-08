using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace LumineDesk.Platform.Windows.Imaging.Jpeg;

/// <summary>
/// 基线 JPEG 编码器，输出与 OpenCV 的 <c>cv2.imencode(".jpg")</c>（libjpeg-turbo，默认参数）逐字节相同：
/// YCbCr 4:2:0、ISLOW 整数 DCT、标准量化表按质量缩放、标准 Huffman 表（不优化）、JFIF 1.01 文件头、无重启间隔。
/// <para>
/// 处理顺序与 libjpeg 相同：每次处理一个 MCU 行（16 行像素）。先做颜色转换和色度下采样，
/// 不足的行和列按 libjpeg 的规则复制边缘（jcprepct.c 的 expand_bottom_edge、jcsample.c 的 expand_right_edge）；
/// 再逐个 MCU（4 个 Y 块、1 个 Cb 块、1 个 Cr 块）做 DCT、量化和 Huffman 编码。
/// 超出图像的 Y 块按 jccoefct.c 编码为空块。
/// </para>
/// <para>实例复用内部缓冲区，不是线程安全的。</para>
/// </summary>
public sealed unsafe class JpegEncoder
{
    /// <summary>默认质量，与 cv2.imencode 的默认值相同。</summary>
    public const int DefaultQuality = 95;

    /// <summary>JPEG 允许的最大边长（libjpeg 的 JPEG_MAX_DIMENSION）。</summary>
    private const int MaxDimension = 65500;

    /// <summary>
    /// 一个 MCU 编码后的最大字节数：6 个块，每块 DC 最多 27 位、63 个 AC 各最多 26 位，约 208 字节，
    /// 每个字节都可能补 0x00，再留一些余量。
    /// </summary>
    private const int MaxBytesPerMcu = 6 * 420;

    /// <summary>亮度量化表。</summary>
    private readonly JpegQuantTable _luminanceQuant;

    /// <summary>色度量化表。</summary>
    private readonly JpegQuantTable _chrominanceQuant;

    /// <summary>亮度 DC 表（标准表，全局共享）。</summary>
    private readonly JpegHuffmanTable _luminanceDc = JpegHuffmanTable.LuminanceDc;

    /// <summary>亮度 AC 表。</summary>
    private readonly JpegHuffmanTable _luminanceAc = JpegHuffmanTable.LuminanceAc;

    /// <summary>色度 DC 表。</summary>
    private readonly JpegHuffmanTable _chrominanceDc = JpegHuffmanTable.ChrominanceDc;

    /// <summary>色度 AC 表。</summary>
    private readonly JpegHuffmanTable _chrominanceAc = JpegHuffmanTable.ChrominanceAc;

    /// <summary>一个块的量化系数，固定地址。</summary>
    private readonly short[] _coefficients = GC.AllocateArray<short>(64, pinned: true);

    /// <summary>当前 MCU 行的 Y 平面（16 行），固定地址。</summary>
    private byte[] _luma = [];

    /// <summary>当前 MCU 行的 Cb 平面（8 行）。</summary>
    private byte[] _cb = [];

    /// <summary>当前 MCU 行的 Cr 平面（8 行）。</summary>
    private byte[] _cr = [];

    /// <summary>下采样前的两行全分辨率 Cb。</summary>
    private byte[] _cbRows = [];

    /// <summary>下采样前的两行全分辨率 Cr。</summary>
    private byte[] _crRows = [];

    /// <summary>输出缓冲区，固定地址。</summary>
    private byte[] _output = [];

    /// <summary>使用默认质量和可用的 SIMD 指令。</summary>
    public JpegEncoder()
        : this(DefaultQuality)
    {
    }

    /// <summary>指定质量（1..100），使用当前 CPU 支持的最高 SIMD 档位。</summary>
    public JpegEncoder(int quality)
        : this(quality, SimdSupport.Best)
    {
    }

    /// <summary>指定质量和 SIMD 档位（测试和基准用来对比各档）；超出 CPU 支持的档位时自动降级。</summary>
    internal JpegEncoder(int quality, SimdLevel simd)
    {
        if (quality is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(quality), quality, "JPEG quality must be between 1 and 100");
        }

        Quality = quality;
        Simd = SimdSupport.Clamp(simd);
        var scale = JpegTables.QualityScaling(quality);
        _luminanceQuant = new JpegQuantTable(JpegTables.ScaleQuantTable(JpegTables.LuminanceQuant, scale));
        _chrominanceQuant = new JpegQuantTable(JpegTables.ScaleQuantTable(JpegTables.ChrominanceQuant, scale));
    }

    /// <summary>质量。</summary>
    public int Quality { get; }

    /// <summary>实际使用的 SIMD 档位。</summary>
    internal SimdLevel Simd { get; }

    /// <summary>编码托管内存中的图像。</summary>
    /// <param name="pixels">像素数据，至少 (height - 1) * stride + width * 每像素字节数。</param>
    /// <param name="width">宽度。</param>
    /// <param name="height">高度。</param>
    /// <param name="stride">每行字节数。</param>
    /// <param name="format">像素格式。</param>
    /// <exception cref="ArgumentException">尺寸或缓冲区长度不对。</exception>
    public byte[] Encode(ReadOnlySpan<byte> pixels, int width, int height, int stride, JpegPixelFormat format)
    {
        Validate(width, height, stride, format);
        var required = (long)(height - 1) * stride + (long)width * BytesPerPixel(format);
        if (pixels.Length < required)
        {
            throw new ArgumentException($"Pixel buffer is too small: {pixels.Length} < {required}", nameof(pixels));
        }

        fixed (byte* source = pixels)
        {
            return EncodeCore(source, width, height, stride, format);
        }
    }

    /// <summary>编码非托管内存中的图像（例如截图帧）。调用方保证地址范围有效。</summary>
    /// <exception cref="ArgumentException">尺寸不对。</exception>
    public byte[] Encode(nint pixels, int width, int height, int stride, JpegPixelFormat format)
    {
        Validate(width, height, stride, format);
        return EncodeCore((byte*)pixels, width, height, stride, format);
    }

    /// <summary>编码主流程。</summary>
    private byte[] EncodeCore(byte* source, int width, int height, int stride, JpegPixelFormat format)
    {
        var simd = Simd;
        var mcuColumns = (width + 15) >> 4;
        var mcuRows = (height + 15) >> 4;
        var lumaBlocksWide = (width + 7) >> 3;
        var lumaBlocksHigh = (height + 7) >> 3;
        var paddedWidth = mcuColumns * 16;
        var chromaWidth = mcuColumns * 8;
        var chromaRowsInImage = (height + 1) >> 1;
        EnsureBuffers(paddedWidth);

        fixed (byte* luma = _luma, cbPlane = _cb, crPlane = _cr, cbRows = _cbRows, crRows = _crRows)
        {
            var coefficients = (short*)Unsafe.AsPointer(ref _coefficients[0]);
            var writer = new JpegBitWriter(BeginOutput(width, height));
            int lastY = 0, lastCb = 0, lastCr = 0;
            for (var mcuRow = 0; mcuRow < mcuRows; mcuRow++)
            {
                // 1. 颜色转换与下采样：8 对像素行 → 16 行 Y、8 行 Cb/Cr
                for (var pair = 0; pair < 8; pair++)
                {
                    var row0 = mcuRow * 16 + pair * 2;
                    var lumaRow = luma + pair * 2 * paddedWidth;
                    if (row0 >= height)
                    {
                        // 图像下方：复制最后一行 Y 与最后一行下采样后的 Cb/Cr（expand_bottom_edge）
                        var lastLuma = luma + (height - 1 - mcuRow * 16) * paddedWidth;
                        Buffer.MemoryCopy(lastLuma, lumaRow, paddedWidth, paddedWidth);
                        Buffer.MemoryCopy(lastLuma, lumaRow + paddedWidth, paddedWidth, paddedWidth);
                        var lastChroma = (chromaRowsInImage - 1 - mcuRow * 8) * chromaWidth;
                        Buffer.MemoryCopy(cbPlane + lastChroma, cbPlane + pair * chromaWidth, chromaWidth, chromaWidth);
                        Buffer.MemoryCopy(crPlane + lastChroma, crPlane + pair * chromaWidth, chromaWidth, chromaWidth);
                        continue;
                    }

                    ConvertRow(source + (long)row0 * stride, format, width, paddedWidth, lumaRow, cbRows, crRows, simd);
                    if (row0 + 1 < height)
                    {
                        ConvertRow(source + (long)(row0 + 1) * stride, format, width, paddedWidth, lumaRow + paddedWidth,
                            cbRows + paddedWidth, crRows + paddedWidth, simd);
                    }
                    else
                    {
                        // 奇数高度的最后一行：复制转换后的一行
                        Buffer.MemoryCopy(lumaRow, lumaRow + paddedWidth, paddedWidth, paddedWidth);
                        Buffer.MemoryCopy(cbRows, cbRows + paddedWidth, paddedWidth, paddedWidth);
                        Buffer.MemoryCopy(crRows, crRows + paddedWidth, paddedWidth, paddedWidth);
                    }

                    JpegColorConverter.Downsample(cbRows, cbRows + paddedWidth, cbPlane + pair * chromaWidth, chromaWidth, simd);
                    JpegColorConverter.Downsample(crRows, crRows + paddedWidth, crPlane + pair * chromaWidth, chromaWidth, simd);
                }

                // 2. 逐个 MCU 编码
                EnsureCapacity(ref writer, mcuColumns * MaxBytesPerMcu);
                for (var mcuColumn = 0; mcuColumn < mcuColumns; mcuColumn++)
                {
                    for (var blockRow = 0; blockRow < 2; blockRow++)
                    {
                        for (var blockColumn = 0; blockColumn < 2; blockColumn++)
                        {
                            var blockX = mcuColumn * 2 + blockColumn;
                            var blockY = mcuRow * 2 + blockRow;
                            if (blockX >= lumaBlocksWide || blockY >= lumaBlocksHigh)
                            {
                                JpegHuffmanEncoder.EncodeEmptyBlock(ref writer, _luminanceDc, _luminanceAc);
                                continue;
                            }

                            var samples = luma + blockRow * 8 * paddedWidth + blockX * 8;
                            var nonzero = JpegForwardDct.Transform(samples, paddedWidth, _luminanceQuant, coefficients, simd);
                            JpegHuffmanEncoder.EncodeBlock(ref writer, coefficients, nonzero, ref lastY, _luminanceDc, _luminanceAc);
                        }
                    }

                    var cbNonzero = JpegForwardDct.Transform(cbPlane + mcuColumn * 8, chromaWidth, _chrominanceQuant, coefficients, simd);
                    JpegHuffmanEncoder.EncodeBlock(ref writer, coefficients, cbNonzero, ref lastCb, _chrominanceDc, _chrominanceAc);
                    var crNonzero = JpegForwardDct.Transform(crPlane + mcuColumn * 8, chromaWidth, _chrominanceQuant, coefficients, simd);
                    JpegHuffmanEncoder.EncodeBlock(ref writer, coefficients, crNonzero, ref lastCr, _chrominanceDc, _chrominanceAc);
                }
            }

            // 3. 补齐最后一个字节，写 EOI
            writer.Flush();
            *writer.Position++ = 0xFF;
            *writer.Position++ = 0xD9;
            var length = (int)(writer.Position - OutputStart);
            return _output.AsSpan(0, length).ToArray();
        }
    }

    /// <summary>转换一行并把 Y、Cb、Cr 向右复制最后一个像素补齐到 MCU 宽度（expand_right_edge）。</summary>
    private static void ConvertRow(byte* source, JpegPixelFormat format, int width, int paddedWidth, byte* y, byte* cb, byte* cr, SimdLevel simd)
    {
        JpegColorConverter.ConvertRow(source, format, width, y, cb, cr, simd);
        if (paddedWidth > width)
        {
            var count = paddedWidth - width;
            new Span<byte>(y + width, count).Fill(y[width - 1]);
            new Span<byte>(cb + width, count).Fill(cb[width - 1]);
            new Span<byte>(cr + width, count).Fill(cr[width - 1]);
        }
    }

    /// <summary>输出缓冲区起始地址。</summary>
    private byte* OutputStart => (byte*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(_output));

    /// <summary>
    /// 准备输出缓冲区并写入文件头，顺序与 libjpeg 相同：
    /// SOI、APP0（JFIF）、DQT×2、SOF0、DHT×4（DC0、AC0、DC1、AC1）、SOS。返回熵编码数据的起始位置。
    /// </summary>
    private byte* BeginOutput(int width, int height)
    {
        var estimate = Math.Max(64 * 1024, width * height);
        if (_output.Length < estimate)
        {
            _output = GC.AllocateUninitializedArray<byte>(estimate, pinned: true);
        }

        var header = new HeaderWriter(OutputStart);

        // SOI
        header.Marker(0xD8);

        // APP0：JFIF 1.01，无单位，像素比 1:1，无缩略图
        header.Marker(0xE0);
        header.Word(16);
        header.Bytes("JFIF\0"u8);
        header.Byte(1);
        header.Byte(1);
        header.Byte(0);
        header.Word(1);
        header.Word(1);
        header.Byte(0);
        header.Byte(0);

        // DQT：每张表一个标记，8 位精度，Z 字形顺序
        WriteQuantTable(ref header, 0, _luminanceQuant);
        WriteQuantTable(ref header, 1, _chrominanceQuant);

        // SOF0：8 位精度，3 个分量。Y 采样 2×2 用表 0，Cb、Cr 采样 1×1 用表 1
        header.Marker(0xC0);
        header.Word(17);
        header.Byte(8);
        header.Word(height);
        header.Word(width);
        header.Byte(3);
        header.Bytes([1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1]);

        // DHT：按扫描中分量的顺序，每张表一个标记
        WriteHuffmanTable(ref header, 0x00, _luminanceDc);
        WriteHuffmanTable(ref header, 0x10, _luminanceAc);
        WriteHuffmanTable(ref header, 0x01, _chrominanceDc);
        WriteHuffmanTable(ref header, 0x11, _chrominanceAc);

        // SOS：3 个分量，Ss = 0，Se = 63，Ah/Al = 0
        header.Marker(0xDA);
        header.Word(12);
        header.Byte(3);
        header.Bytes([1, 0x00, 2, 0x11, 3, 0x11, 0, 63, 0]);
        return header.Position;
    }

    /// <summary>写一个 DQT 标记。</summary>
    private static void WriteQuantTable(ref HeaderWriter header, int index, JpegQuantTable table)
    {
        header.Marker(0xDB);
        header.Word(2 + 1 + 64);
        header.Byte(index);
        var natural = JpegTables.NaturalOrderSpan;
        for (var k = 0; k < 64; k++)
        {
            header.Byte(table.Values[natural[k]]);
        }
    }

    /// <summary>写一个 DHT 标记。</summary>
    private static void WriteHuffmanTable(ref HeaderWriter header, int index, JpegHuffmanTable table)
    {
        header.Marker(0xC4);
        header.Word(2 + 1 + 16 + table.Values.Length);
        header.Byte(index);
        header.Bytes(table.Bits);
        header.Bytes(table.Values);
    }

    /// <summary>确保输出缓冲区还有 <paramref name="needed"/> 字节，不够时扩容并更新写位器的位置。</summary>
    private void EnsureCapacity(ref JpegBitWriter writer, int needed)
    {
        var used = (int)(writer.Position - OutputStart);
        if (_output.Length - used >= needed)
        {
            return;
        }

        var grown = GC.AllocateUninitializedArray<byte>(Math.Max(_output.Length * 2, used + needed), pinned: true);
        _output.AsSpan(0, used).CopyTo(grown);
        _output = grown;
        writer.Position = OutputStart + used;
    }

    /// <summary>按 MCU 行宽度准备平面缓冲区。</summary>
    private void EnsureBuffers(int paddedWidth)
    {
        if (_cbRows.Length >= paddedWidth * 2)
        {
            return;
        }

        _luma = GC.AllocateUninitializedArray<byte>(paddedWidth * 16, pinned: true);
        _cb = GC.AllocateUninitializedArray<byte>(paddedWidth / 2 * 8, pinned: true);
        _cr = GC.AllocateUninitializedArray<byte>(paddedWidth / 2 * 8, pinned: true);
        _cbRows = GC.AllocateUninitializedArray<byte>(paddedWidth * 2, pinned: true);
        _crRows = GC.AllocateUninitializedArray<byte>(paddedWidth * 2, pinned: true);
    }

    /// <summary>检查参数。</summary>
    private static void Validate(int width, int height, int stride, JpegPixelFormat format)
    {
        if (width is < 1 or > MaxDimension || height is < 1 or > MaxDimension)
        {
            throw new ArgumentException($"Unsupported JPEG size {width}x{height}");
        }

        if (stride < width * BytesPerPixel(format))
        {
            throw new ArgumentException($"Stride {stride} is smaller than one row of {width} pixels", nameof(stride));
        }
    }

    /// <summary>每像素字节数。</summary>
    private static int BytesPerPixel(JpegPixelFormat format) => format == JpegPixelFormat.Bgra32 ? 4 : 3;

    /// <summary>文件头的顺序写入器。</summary>
    private ref struct HeaderWriter(byte* start)
    {
        /// <summary>当前位置。</summary>
        public byte* Position = start;

        /// <summary>写一个字节。</summary>
        public void Byte(int value) => *Position++ = (byte)value;

        /// <summary>写一个大端 16 位数。</summary>
        public void Word(int value)
        {
            Byte(value >> 8);
            Byte(value);
        }

        /// <summary>写一个标记（0xFF 后跟标记码）。</summary>
        public void Marker(int code)
        {
            Byte(0xFF);
            Byte(code);
        }

        /// <summary>写一串字节。</summary>
        public void Bytes(ReadOnlySpan<byte> values)
        {
            foreach (var value in values)
            {
                Byte(value);
            }
        }
    }
}
