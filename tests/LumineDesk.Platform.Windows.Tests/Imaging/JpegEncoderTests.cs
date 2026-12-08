using System.Security.Cryptography;
using System.Text.Json.Nodes;
using LumineDesk.Core.Configuration;
using LumineDesk.Platform.Windows.Capture;
using LumineDesk.Platform.Windows.Imaging;
using LumineDesk.Platform.Windows.Imaging.Jpeg;
using OpenCvSharp;

namespace LumineDesk.Platform.Windows.Tests.Imaging;

/// <summary>
/// C# JPEG 编码器与 OpenCV（libjpeg-turbo）逐字节比较。OpenCV 只在测试中作为对照。
/// </summary>
public sealed class JpegEncoderTests
{
    /// <summary>覆盖奇偶宽高、不足一个块、不足一个 MCU、需要空块的尺寸。</summary>
    public static IEnumerable<object[]> Sizes() =>
    [
        [1, 1], [2, 3], [7, 5], [8, 8], [9, 7], [15, 17], [16, 16], [17, 33], [31, 9], [33, 31],
        [40, 24], [100, 75], [853, 480], [641, 359], [640, 360], [1280, 720],
    ];

    /// <summary>画面内容。</summary>
    public enum Content
    {
        /// <summary>平滑渐变加少量噪声，接近游戏画面。</summary>
        Gradient,

        /// <summary>均匀随机噪声，系数大、Huffman 码长。</summary>
        Noise,

        /// <summary>每个通道随机取 0 或 255，DCT 系数达到极值。</summary>
        Extremes,
    }

    /// <summary>所有尺寸、内容、像素格式、SIMD 档位（AVX2、SSE4.1、标量）都与 OpenCV 相同。</summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Encode_MatchesOpenCv(int width, int height, Content content, JpegPixelFormat format, string simdLevel)
    {
        var simd = Enum.Parse<SimdLevel>(simdLevel);
        var channels = format == JpegPixelFormat.Bgra32 ? 4 : 3;
        var pixels = Generate(width, height, channels, content, seed: width * 131 + height);
        var expected = EncodeWithOpenCv(pixels, width, height, width * channels, channels, JpegEncoder.DefaultQuality);
        var actual = new JpegEncoder(JpegEncoder.DefaultQuality, simd).Encode(pixels, width, height, width * channels, format);
        AssertSameBytes(expected, actual);
    }

    /// <summary>测试用例：全部尺寸 × 内容 × 格式 × SIMD 档位。</summary>
    public static IEnumerable<object[]> Cases()
    {
        foreach (var size in Sizes())
        {
            foreach (var content in Enum.GetValues<Content>())
            {
                foreach (var format in Enum.GetValues<JpegPixelFormat>())
                {
                    foreach (var simd in Enum.GetNames<SimdLevel>())
                    {
                        yield return [size[0], size[1], content, format, simd];
                    }
                }
            }
        }
    }

    /// <summary>1920×1080 整帧（截图原尺寸）与 OpenCV 相同。</summary>
    [Theory]
    [InlineData(Content.Gradient)]
    [InlineData(Content.Noise)]
    public void Encode_FullFrame_MatchesOpenCv(Content content)
    {
        var pixels = Generate(1920, 1080, 4, content, seed: 7);
        var expected = EncodeWithOpenCv(pixels, 1920, 1080, 1920 * 4, 4, JpegEncoder.DefaultQuality);
        AssertSameBytes(expected, new JpegEncoder().Encode(pixels, 1920, 1080, 1920 * 4, JpegPixelFormat.Bgra32));
    }

    /// <summary>其他质量（量化值为 1、2 的幂、上限 255 等情况）与 OpenCV 相同。</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(50)]
    [InlineData(75)]
    [InlineData(90)]
    [InlineData(100)]
    public void Encode_OtherQualities_MatchOpenCv(int quality)
    {
        foreach (var simd in Enum.GetValues<SimdLevel>())
        {
            var pixels = Generate(97, 61, 3, Content.Noise, seed: quality);
            var expected = EncodeWithOpenCv(pixels, 97, 61, 97 * 3, 3, quality);
            AssertSameBytes(expected, new JpegEncoder(quality, simd).Encode(pixels, 97, 61, 97 * 3, JpegPixelFormat.Bgr24));
        }
    }

    /// <summary>行尾有填充（stride 大于一行像素）时结果不变。</summary>
    [Fact]
    public void Encode_RespectsStride()
    {
        const int width = 45, height = 29, stride = 45 * 4 + 28;
        // 每行 stride 字节（52 个像素），只编码前 45 个
        var pixels = Generate(stride / 4, height, 4, Content.Gradient, seed: 3);
        var expected = EncodeWithOpenCv(pixels, width, height, stride, 4, JpegEncoder.DefaultQuality);
        AssertSameBytes(expected, new JpegEncoder().Encode(pixels, width, height, stride, JpegPixelFormat.Bgra32));
    }

    /// <summary>同一实例连续编码不同尺寸，结果互不影响。</summary>
    [Fact]
    public void Encode_ReusesBuffersAcrossSizes()
    {
        var encoder = new JpegEncoder();
        foreach (var (width, height) in new[] { (1280, 720), (33, 31), (640, 360), (1280, 720) })
        {
            var pixels = Generate(width, height, 4, Content.Noise, seed: width);
            var expected = EncodeWithOpenCv(pixels, width, height, width * 4, 4, JpegEncoder.DefaultQuality);
            AssertSameBytes(expected, encoder.Encode(pixels, width, height, width * 4, JpegPixelFormat.Bgra32));
        }
    }

    /// <summary>
    /// 对金标测试画面按原版流程预处理后编码，结果与 Python cv2 的 JPEG 字节相同（TestData/imaging_golden.json）。
    /// </summary>
    [Theory]
    [MemberData(nameof(OpenCvFrameEncoderTests.Cases), MemberType = typeof(OpenCvFrameEncoderTests))]
    public void Encode_MatchesPythonCv2Golden(string frameSize)
    {
        var golden = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "imaging_golden.json")))!;
        var expected = golden["cases"]!.AsArray().Single(item => item!["frame_size"]!.GetValue<string>() == frameSize)!;
        using var pool = new FrameBufferPool();
        using var frame = TestFrames.Pattern(pool);
        using var opencv = new OpenCvFrameEncoder();
        var bgr = opencv.PreprocessedPixels(frame, FrameSize.Parse(frameSize));
        var width = expected["width"]!.GetValue<int>();
        var height = expected["height"]!.GetValue<int>();

        foreach (var simd in Enum.GetValues<SimdLevel>())
        {
            var jpeg = new JpegEncoder(JpegEncoder.DefaultQuality, simd).Encode(bgr, width, height, width * 3, JpegPixelFormat.Bgr24);
            Assert.Equal(expected["jpeg_length"]!.GetValue<int>(), jpeg.Length);
            Assert.Equal(expected["jpeg_sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(jpeg)));
        }
    }

    /// <summary>测试机应支持 AVX2 和 SSE4.1，否则上面的用例实际只测到了较低的档位。</summary>
    [Fact]
    public void TestMachine_SupportsAllSimdLevels()
    {
        Assert.Equal(SimdLevel.Avx2, new JpegEncoder(JpegEncoder.DefaultQuality, SimdLevel.Avx2).Simd);
        Assert.Equal(SimdLevel.Sse41, new JpegEncoder(JpegEncoder.DefaultQuality, SimdLevel.Sse41).Simd);
    }

    /// <summary>不支持 BMI1 的 CPU 上求最低位序号的 de Bruijn 方法，对每个位置以及更高位任意取值都正确。</summary>
    [Fact]
    public unsafe void LowestBitIndexDeBruijn_MatchesTrailingZeroCount()
    {
        var random = new Random(1);
        for (var i = 0; i < 64; i++)
        {
            var bit = 1UL << i;
            Assert.Equal(i, JpegHuffmanEncoder.LowestBitIndexDeBruijn(bit, JpegTables.DeBruijn));
            for (var n = 0; n < 100; n++)
            {
                // 64 位随机数（NextInt64 最高位总是 0，所以拼两次），只保留高于 i 的位
                var random64 = (ulong)random.NextInt64() ^ ((ulong)random.NextInt64() << 1);
                var bits = bit | (random64 & ~(bit * 2 - 1));
                Assert.Equal(i, JpegHuffmanEncoder.LowestBitIndexDeBruijn(bits, JpegTables.DeBruijn));
            }
        }
    }

    /// <summary>参数检查。</summary>
    [Fact]
    public void Encode_RejectsInvalidArguments()
    {
        var encoder = new JpegEncoder();
        Assert.Throws<ArgumentException>(() => encoder.Encode(new byte[12], 0, 1, 12, JpegPixelFormat.Bgra32));
        Assert.Throws<ArgumentException>(() => encoder.Encode(new byte[12], 4, 1, 8, JpegPixelFormat.Bgra32));
        Assert.Throws<ArgumentException>(() => encoder.Encode(new byte[11], 2, 2, 6, JpegPixelFormat.Bgr24));
        Assert.Throws<ArgumentOutOfRangeException>(() => new JpegEncoder(0));
    }

    /// <summary>用 OpenCV 编码（与 cv2.imencode 相同的默认参数，只改质量）。</summary>
    private static byte[] EncodeWithOpenCv(byte[] pixels, int width, int height, int stride, int channels, int quality)
    {
        unsafe
        {
            fixed (byte* data = pixels)
            {
                using var mat = Mat.FromPixelData(height, width, channels == 4 ? MatType.CV_8UC4 : MatType.CV_8UC3, (nint)data, stride);
                Cv2.ImEncode(".jpg", mat, out var jpeg, new ImageEncodingParam(ImwriteFlags.JpegQuality, quality));
                return jpeg;
            }
        }
    }

    /// <summary>生成确定性的测试画面，按 <paramref name="width"/> 个像素一行紧密排列。</summary>
    private static byte[] Generate(int width, int height, int channels, Content content, int seed)
    {
        var random = new Random(seed);
        var pixels = new byte[width * height * channels];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                for (var c = 0; c < channels; c++)
                {
                    pixels[(y * width + x) * channels + c] = content switch
                    {
                        Content.Gradient => (byte)Math.Clamp((x * (c + 1) * 3 + y * (3 - c) * 2) / 4 % 256 + random.Next(-6, 7), 0, 255),
                        Content.Noise => (byte)random.Next(256),
                        _ => random.Next(2) == 0 ? (byte)0 : (byte)255,
                    };
                }
            }
        }

        return pixels;
    }

    /// <summary>比较字节，不同时报告第一个不同的位置（比整段数组比较更好定位）。</summary>
    private static void AssertSameBytes(byte[] expected, byte[] actual)
    {
        var length = Math.Min(expected.Length, actual.Length);
        for (var i = 0; i < length; i++)
        {
            if (expected[i] != actual[i])
            {
                Assert.Fail($"First difference at byte {i} of {expected.Length} (actual length {actual.Length}): expected 0x{expected[i]:X2}, actual 0x{actual[i]:X2}");
            }
        }

        Assert.Equal(expected.Length, actual.Length);
    }
}
