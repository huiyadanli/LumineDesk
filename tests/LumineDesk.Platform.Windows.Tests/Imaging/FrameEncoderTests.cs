using System.Security.Cryptography;
using System.Text.Json.Nodes;
using LumineDesk.Core.Configuration;
using LumineDesk.Platform.Windows.Capture;
using LumineDesk.Platform.Windows.Imaging;

namespace LumineDesk.Platform.Windows.Tests.Imaging;

/// <summary>
/// C# 帧编码器与 <see cref="OpenCvFrameEncoder"/> 以及 Python cv2 的金标结果比较。
/// </summary>
public sealed class FrameEncoderTests : IDisposable
{
    /// <summary>cv2 生成的期望结果。</summary>
    private static readonly JsonObject Golden =
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "imaging_golden.json")))!.AsObject();

    /// <summary>缓冲池。</summary>
    private readonly FrameBufferPool _pool = new();

    /// <summary>对照用的 OpenCV 实现。</summary>
    private readonly OpenCvFrameEncoder _opencv = new();

    /// <summary>游戏窗口尺寸 × 模型输入尺寸：恰好一半、非整数比例、窗口化（客户区不规则）、不缩放、源图比目标小。</summary>
    public static IEnumerable<object[]> Cases() =>
        from window in new[] { (1920, 1080), (2560, 1440), (1366, 768), (1920, 1009), (1280, 720), (800, 600) }
        from frameSize in new[] { "1280x720", "960x540", "864x480", "auto" }
        select new object[] { window.Item1, window.Item2, frameSize };

    /// <summary>JPEG 字节、尺寸和签名都与 OpenCV 实现相同。</summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void MatchesOpenCvFrameEncoder(int width, int height, string frameSize)
    {
        using var frame = TestFrames.Pattern(_pool, width, height);
        var size = FrameSize.Parse(frameSize);
        foreach (var simd in Enum.GetValues<SimdLevel>())
        {
            var encoder = new FrameEncoder(simd);
            var expected = _opencv.Encode(frame, size);
            var actual = encoder.Encode(frame, size);
            Assert.Equal(expected.Width, actual.Width);
            Assert.Equal(expected.Height, actual.Height);
            Assert.Equal(expected.Jpeg, actual.Jpeg);
            Assert.Equal(_opencv.ComputeSignature(frame), encoder.ComputeSignature(frame));
        }
    }

    /// <summary>缩放后的像素和 JPEG 与 Python cv2 按原版流程（整帧 BGRA→BGR 后缩放、编码）的结果相同。</summary>
    [Theory]
    [MemberData(nameof(OpenCvFrameEncoderTests.Cases), MemberType = typeof(OpenCvFrameEncoderTests))]
    public void MatchesPythonCv2Golden(string frameSize)
    {
        var expected = Golden["cases"]!.AsArray().Single(item => item!["frame_size"]!.GetValue<string>() == frameSize)!;
        using var frame = TestFrames.Pattern(_pool);
        var encoder = new FrameEncoder();

        var bgra = encoder.PreprocessedPixels(frame, FrameSize.Parse(frameSize));
        var bgr = new byte[bgra.Length / 4 * 3];
        for (var i = 0; i < bgra.Length / 4; i++)
        {
            bgr[i * 3] = bgra[i * 4];
            bgr[i * 3 + 1] = bgra[i * 4 + 1];
            bgr[i * 3 + 2] = bgra[i * 4 + 2];
        }

        Assert.Equal(expected["pixels_sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(bgr)));

        var encoded = encoder.Encode(frame, FrameSize.Parse(frameSize));
        Assert.Equal(expected["width"]!.GetValue<int>(), encoded.Width);
        Assert.Equal(expected["height"]!.GetValue<int>(), encoded.Height);
        Assert.Equal(expected["jpeg_sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(encoded.Jpeg)));
        Assert.True(encoded.ResizeMs >= 0 && encoded.EncodeMs > 0);
    }

    /// <summary>签名与原版 int(mean(INTER_AREA 20×12)) 完全相同；纯色画面的签名为该颜色。</summary>
    [Fact]
    public void Signature_MatchesGoldenAndSolid()
    {
        var encoder = new FrameEncoder();
        using (var frame = TestFrames.Pattern(_pool))
        {
            var expected = Golden["signature"]!.AsArray().Select(value => value!.GetValue<int>()).ToArray();
            Assert.Equal(expected, encoder.ComputeSignature(frame));
        }

        using var solid = TestFrames.Solid(_pool, 640, 360, 77);
        Assert.All(encoder.ComputeSignature(solid), value => Assert.Equal(77, value));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _opencv.Dispose();
        _pool.Dispose();
    }
}
