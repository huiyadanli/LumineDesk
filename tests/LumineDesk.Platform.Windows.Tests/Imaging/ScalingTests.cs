using LumineDesk.Platform.Windows.Imaging;
using LumineDesk.Platform.Windows.Imaging.Scaling;
using OpenCvSharp;

namespace LumineDesk.Platform.Windows.Tests.Imaging;

/// <summary>
/// C# 缩放与 OpenCV <c>cv::resize</c> 逐字节比较（BGRA，源图带行填充）。OpenCV 只在测试中作为对照。
/// </summary>
public sealed unsafe class ScalingTests
{
    /// <summary>画面内容。</summary>
    public enum Content
    {
        /// <summary>均匀随机噪声。</summary>
        Noise,

        /// <summary>每个通道随机取 0 或 255（插值结果达到上下限）。</summary>
        Extremes,
    }

    /// <summary>
    /// 双线性缩放的尺寸：常见分辨率之间的缩小、恰好一半（走 2×2 平均）、非整数比例、单方向不变、
    /// 很小的图、放大（坐标越界被夹住的情况）。
    /// </summary>
    public static IEnumerable<object[]> LinearSizes() =>
    [
        [1920, 1080, 1280, 720], [1920, 1080, 960, 540], [1920, 1080, 853, 480], [2560, 1440, 1920, 1080],
        [2560, 1440, 1280, 720], [1366, 768, 1280, 720], [1921, 1081, 1280, 720], [3840, 2160, 1920, 1080],
        [1280, 721, 1280, 720], [100, 75, 67, 50], [33, 31, 17, 16], [7, 5, 3, 2], [5, 3, 4, 2], [2, 2, 1, 1],
        [20, 10, 32, 32], [64, 32, 32, 32], [300, 200, 150, 100], [17, 9, 8, 4], [1, 1, 3, 2], [3000, 7, 1000, 3],
    ];

    /// <summary>签名（缩到 20×12）的源尺寸：整数倍、恰好一半、非整数倍、相同尺寸、放大、单方向放大、行数超过 257 的整数倍。</summary>
    public static IEnumerable<object[]> AreaSizes() =>
    [
        [1920, 1080], [1280, 720], [2560, 1440], [3440, 1440], [40, 24], [1366, 768], [1281, 721], [1600, 900],
        [1920, 1009], [20, 12], [10, 6], [15, 20], [60, 3600], [19, 13], [41, 25],
    ];

    /// <summary>双线性缩放用例：尺寸 × 内容 × SIMD 档位。</summary>
    public static IEnumerable<object[]> LinearCases() =>
        from size in LinearSizes()
        from content in Enum.GetValues<Content>()
        from simd in Enum.GetNames<SimdLevel>()
        select new object[] { size[0], size[1], size[2], size[3], content, simd };

    /// <summary>区域插值用例：尺寸 × 内容 × SIMD 档位。</summary>
    public static IEnumerable<object[]> AreaCases() =>
        from size in AreaSizes()
        from content in Enum.GetValues<Content>()
        from simd in Enum.GetNames<SimdLevel>()
        select new object[] { size[0], size[1], content, simd };

    /// <summary>双线性缩放与 INTER_LINEAR 相同。</summary>
    [Theory]
    [MemberData(nameof(LinearCases))]
    public void Linear_MatchesOpenCv(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, Content content, string simdLevel)
    {
        var (pixels, stride) = Generate(sourceWidth, sourceHeight, content, seed: sourceWidth * 7 + targetWidth);
        var expected = ResizeWithOpenCv(pixels, sourceWidth, sourceHeight, stride, targetWidth, targetHeight, InterpolationFlags.Linear);

        var actual = new byte[targetWidth * targetHeight * 4];
        var resizer = new LinearResizer();
        fixed (byte* source = pixels)
        fixed (byte* target = actual)
        {
            // 调两次：第二次复用缓存的计划和行缓冲
            for (var i = 0; i < 2; i++)
            {
                Array.Clear(actual);
                resizer.Resize(source, sourceWidth, sourceHeight, stride, target, targetWidth, targetHeight, targetWidth * 4, Enum.Parse<SimdLevel>(simdLevel));
                AssertSameBytes(expected, actual, targetWidth);
            }
        }
    }

    /// <summary>区域插值缩到 20×12 与 INTER_AREA 相同。</summary>
    [Theory]
    [MemberData(nameof(AreaCases))]
    public void Area_MatchesOpenCv(int sourceWidth, int sourceHeight, Content content, string simdLevel)
    {
        const int targetWidth = 20, targetHeight = 12;
        var (pixels, stride) = Generate(sourceWidth, sourceHeight, content, seed: sourceWidth * 13 + sourceHeight);
        var expected = ResizeWithOpenCv(pixels, sourceWidth, sourceHeight, stride, targetWidth, targetHeight, InterpolationFlags.Area);

        var actual = new byte[targetWidth * targetHeight * 4];
        fixed (byte* source = pixels)
        fixed (byte* target = actual)
        {
            new AreaResizer().Resize(source, sourceWidth, sourceHeight, stride, target, targetWidth, targetHeight, Enum.Parse<SimdLevel>(simdLevel));
        }

        AssertSameBytes(expected, actual, targetWidth);
    }

    /// <summary>同一实例在不同尺寸之间切换，结果互不影响。</summary>
    [Fact]
    public void Linear_SwitchesBetweenSizes()
    {
        var resizer = new LinearResizer();
        foreach (var (sw, sh, dw, dh) in new[] { (1920, 1080, 1280, 720), (1366, 768, 1280, 720), (1920, 1080, 960, 540), (1920, 1080, 1280, 720) })
        {
            var (pixels, stride) = Generate(sw, sh, Content.Noise, seed: sw + dw);
            var expected = ResizeWithOpenCv(pixels, sw, sh, stride, dw, dh, InterpolationFlags.Linear);
            var actual = new byte[dw * dh * 4];
            fixed (byte* source = pixels)
            fixed (byte* target = actual)
            {
                resizer.Resize(source, sw, sh, stride, target, dw, dh, dw * 4, SimdSupport.Best);
            }

            AssertSameBytes(expected, actual, dw);
        }
    }

    /// <summary>用 OpenCV 缩放，结果按目标宽度紧密排列。</summary>
    private static byte[] ResizeWithOpenCv(byte[] pixels, int width, int height, int stride, int targetWidth, int targetHeight, InterpolationFlags interpolation)
    {
        fixed (byte* data = pixels)
        {
            using var source = Mat.FromPixelData(height, width, MatType.CV_8UC4, (nint)data, stride);
            using var resized = new Mat();
            Cv2.Resize(source, resized, new Size(targetWidth, targetHeight), 0, 0, interpolation);
            var bytes = new byte[targetWidth * targetHeight * 4];
            for (var row = 0; row < targetHeight; row++)
            {
                new ReadOnlySpan<byte>((byte*)resized.Data + row * resized.Step(), targetWidth * 4).CopyTo(bytes.AsSpan(row * targetWidth * 4));
            }

            return bytes;
        }
    }

    /// <summary>生成确定性的 BGRA 画面，每行末尾有 12 字节填充（填充为 0xCD，读到填充会产生差异）。</summary>
    private static (byte[] Pixels, int Stride) Generate(int width, int height, Content content, int seed)
    {
        var stride = width * 4 + 12;
        var random = new Random(seed);
        var pixels = new byte[stride * height];
        pixels.AsSpan().Fill(0xCD);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width * 4; x++)
            {
                pixels[y * stride + x] = content == Content.Noise ? (byte)random.Next(256) : random.Next(2) == 0 ? (byte)0 : (byte)255;
            }
        }

        return (pixels, stride);
    }

    /// <summary>比较字节，不同时报告第一个不同的像素位置。</summary>
    private static void AssertSameBytes(byte[] expected, byte[] actual, int width)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i] != actual[i])
            {
                var pixel = i / 4;
                Assert.Fail($"First difference at x={pixel % width}, y={pixel / width}, channel {i % 4}: expected {expected[i]}, actual {actual[i]}");
            }
        }
    }
}
