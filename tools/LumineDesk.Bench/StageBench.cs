using System.Diagnostics;
using System.Runtime.CompilerServices;
using LumineDesk.Platform.Windows.Imaging;
using LumineDesk.Platform.Windows.Imaging.Jpeg;
using OpenCvSharp;

namespace LumineDesk.Bench;

/// <summary>
/// 分阶段计时 C# 编码器：颜色转换与下采样、DCT 与量化、Huffman 编码。用于找出瓶颈。
/// 用法：<c>dotnet run -c Release --project tools/LumineDesk.Bench -- stages</c>。
/// </summary>
internal static unsafe class StageBench
{
    /// <summary>对一张 BGRA 图像分别计时三个阶段。</summary>
    public static void Run(Mat bgra, string label)
    {
        var simd = SimdSupport.Best;
        var width = bgra.Width;
        var height = bgra.Height;
        var stride = (int)bgra.Step();
        var source = (byte*)bgra.Data;
        var chromaWidth = width / 2;
        var chromaHeight = height / 2;

        // 整幅平面（为简化只用宽高都是 16 的倍数的尺寸）
        var luma = GC.AllocateArray<byte>(width * height, pinned: true);
        var cb = GC.AllocateArray<byte>(chromaWidth * chromaHeight, pinned: true);
        var cr = GC.AllocateArray<byte>(chromaWidth * chromaHeight, pinned: true);
        var cbRows = GC.AllocateArray<byte>(width * 2, pinned: true);
        var crRows = GC.AllocateArray<byte>(width * 2, pinned: true);
        var blocks = width / 8 * (height / 8) + 2 * (chromaWidth / 8) * (chromaHeight / 8);
        var coefficients = GC.AllocateArray<short>(blocks * 64, pinned: true);
        var masks = new ulong[blocks];
        var output = GC.AllocateArray<byte>(width * height * 4, pinned: true);

        var quality = JpegTables.QualityScaling(JpegEncoder.DefaultQuality);
        var lumaQuant = new JpegQuantTable(JpegTables.ScaleQuantTable(JpegTables.LuminanceQuant, quality));
        var chromaQuant = new JpegQuantTable(JpegTables.ScaleQuantTable(JpegTables.ChrominanceQuant, quality));
        var lumaDc = JpegHuffmanTable.LuminanceDc;
        var lumaAc = JpegHuffmanTable.LuminanceAc;
        var chromaDc = JpegHuffmanTable.ChrominanceDc;
        var chromaAc = JpegHuffmanTable.ChrominanceAc;

        {
            var y = Pin(luma);
            var cbPlane = Pin(cb);
            var crPlane = Pin(cr);
            var cbTemp = Pin(cbRows);
            var crTemp = Pin(crRows);
            var coef = (short*)Unsafe.AsPointer(ref coefficients[0]);
            var outStart = (byte*)Unsafe.AsPointer(ref output[0]);

            void Color()
            {
                for (var row = 0; row < height; row += 2)
                {
                    JpegColorConverter.ConvertRow(source + row * stride, JpegPixelFormat.Bgra32, width, y + row * width, cbTemp, crTemp, simd);
                    JpegColorConverter.ConvertRow(source + (row + 1) * stride, JpegPixelFormat.Bgra32, width, y + (row + 1) * width, cbTemp + width, crTemp + width, simd);
                    JpegColorConverter.Downsample(cbTemp, cbTemp + width, cbPlane + row / 2 * chromaWidth, chromaWidth, simd);
                    JpegColorConverter.Downsample(crTemp, crTemp + width, crPlane + row / 2 * chromaWidth, chromaWidth, simd);
                }
            }

            // 按 MCU 顺序排列块：4 个 Y、Cb、Cr
            void Dct()
            {
                var block = 0;
                for (var my = 0; my < height / 16; my++)
                {
                    for (var mx = 0; mx < width / 16; mx++)
                    {
                        for (var j = 0; j < 2; j++)
                        {
                            for (var i = 0; i < 2; i++)
                            {
                                masks[block] = JpegForwardDct.Transform(y + (my * 16 + j * 8) * width + mx * 16 + i * 8, width, lumaQuant, coef + block * 64, simd);
                                block++;
                            }
                        }

                        masks[block] = JpegForwardDct.Transform(cbPlane + my * 8 * chromaWidth + mx * 8, chromaWidth, chromaQuant, coef + block * 64, simd);
                        block++;
                        masks[block] = JpegForwardDct.Transform(crPlane + my * 8 * chromaWidth + mx * 8, chromaWidth, chromaQuant, coef + block * 64, simd);
                        block++;
                    }
                }
            }

            long Huffman()
            {
                var writer = new JpegBitWriter(outStart);
                int lastY = 0, lastCb = 0, lastCr = 0;
                for (var block = 0; block < blocks; block += 6)
                {
                    for (var i = 0; i < 4; i++)
                    {
                        JpegHuffmanEncoder.EncodeBlock(ref writer, coef + (block + i) * 64, masks[block + i], ref lastY, lumaDc, lumaAc);
                    }

                    JpegHuffmanEncoder.EncodeBlock(ref writer, coef + (block + 4) * 64, masks[block + 4], ref lastCb, chromaDc, chromaAc);
                    JpegHuffmanEncoder.EncodeBlock(ref writer, coef + (block + 5) * 64, masks[block + 5], ref lastCr, chromaDc, chromaAc);
                }

                writer.Flush();
                return writer.Position - outStart;
            }

            var nonzero = 0L;
            Color();
            Dct();
            for (var b = 0; b < blocks; b++)
            {
                nonzero += (long)ulong.PopCount(masks[b]);
            }

            var bytes = Huffman();
            Console.WriteLine($"{label} {width}x{height} {simd}: {blocks} 块，非零系数 {nonzero}（每块 {nonzero / (double)blocks:F1}），熵编码 {bytes / 1024.0:F0} KB");
            Report("颜色转换+下采样", Color);
            Report("DCT+量化", Dct);
            Report("Huffman", () => Huffman());
            Console.WriteLine();
        }
    }

    /// <summary>固定地址数组的首地址。</summary>
    private static byte* Pin(byte[] array) => (byte*)Unsafe.AsPointer(ref array[0]);

    /// <summary>预热后计时，输出中位数。</summary>
    private static void Report(string name, Action action)
    {
        for (var i = 0; i < 200; i++)
        {
            action();
        }

        var samples = new double[300];
        for (var i = 0; i < samples.Length; i++)
        {
            var started = Stopwatch.GetTimestamp();
            action();
            samples[i] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }

        Array.Sort(samples);
        Console.WriteLine($"  {name,-16} p50 {samples[150]:F3} ms");
    }
}
