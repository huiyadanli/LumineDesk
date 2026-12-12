using System.Security.Cryptography;
using System.Text.Json.Nodes;
using LumineDesk.Core.Configuration;
using LumineDesk.Platform.Windows.Capture;
using LumineDesk.Platform.Windows.Imaging;
using OpenCvSharp;

namespace LumineDesk.Platform.Windows.Tests.Imaging;

/// <summary>
/// 预处理与签名，和 Python cv2 按原版流程（整帧 BGRA→BGR 后缩放）生成的结果比较。
/// </summary>
public sealed class OpenCvFrameEncoderTests : IDisposable
{
    /// <summary>cv2 生成的期望结果。</summary>
    private static readonly JsonObject Golden =
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "imaging_golden.json")))!.AsObject();

    /// <summary>缓冲池。</summary>
    private readonly FrameBufferPool _pool = new();

    /// <summary>编码器。</summary>
    private readonly OpenCvFrameEncoder _encoder = new();

    /// <summary>全部尺寸用例。</summary>
    public static IEnumerable<object[]> Cases() =>
        Golden["cases"]!.AsArray().Select(item => new object[] { item!["frame_size"]!.GetValue<string>() });

    /// <summary>直接缩放 BGRA 得到的 BGR 像素与原版逐字节相同。</summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Preprocess_MatchesOriginalPixels(string frameSize)
    {
        var expected = Case(frameSize);
        using var frame = TestFrames.Pattern(_pool);
        var pixels = _encoder.PreprocessedPixels(frame, FrameSize.Parse(frameSize));
        Assert.Equal(expected["width"]!.GetValue<int>() * expected["height"]!.GetValue<int>() * 3, pixels.Length);
        Assert.Equal(expected["pixels_sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(pixels)));
    }

    /// <summary>
    /// JPEG 与 cv2.imencode(".jpg") 的输出逐字节相同（默认质量 95、4:2:0），尺寸正确且可解码。
    /// </summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Encode_MatchesOriginalJpegBytes(string frameSize)
    {
        var expected = Case(frameSize);
        using var frame = TestFrames.Pattern(_pool);
        var encoded = _encoder.Encode(frame, FrameSize.Parse(frameSize));
        Assert.Equal(expected["width"]!.GetValue<int>(), encoded.Width);
        Assert.Equal(expected["height"]!.GetValue<int>(), encoded.Height);
        Assert.True(encoded.ResizeMs >= 0 && encoded.EncodeMs > 0);
        Assert.Equal(expected["jpeg_length"]!.GetValue<int>(), encoded.Jpeg.Length);
        Assert.Equal(expected["jpeg_sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(encoded.Jpeg)));

        using var decoded = Cv2.ImDecode(encoded.Jpeg, ImreadModes.Color);
        Assert.Equal(encoded.Width, decoded.Width);
        Assert.Equal(encoded.Height, decoded.Height);
    }

    /// <summary>签名与原版 int(mean(INTER_AREA 20×12)) 完全相同。</summary>
    [Fact]
    public void Signature_MatchesOriginal()
    {
        using var frame = TestFrames.Pattern(_pool);
        var expected = Golden["signature"]!.AsArray().Select(value => value!.GetValue<int>()).ToArray();
        Assert.Equal(expected, _encoder.ComputeSignature(frame));
    }

    /// <summary>纯色画面的签名为该颜色；不是本平台的帧时报错。</summary>
    [Fact]
    public void Signature_SolidAndForeignFrames()
    {
        using var frame = TestFrames.Solid(_pool, 640, 360, 77);
        Assert.All(_encoder.ComputeSignature(frame), value => Assert.Equal(77, value));
        Assert.Throws<ArgumentException>(() => _encoder.ComputeSignature(new ForeignFrame()));
    }

    /// <summary>取出用例。</summary>
    private static JsonObject Case(string frameSize) =>
        Golden["cases"]!.AsArray().Select(item => item!.AsObject()).Single(item => item["frame_size"]!.GetValue<string>() == frameSize);

    /// <inheritdoc />
    public void Dispose()
    {
        _encoder.Dispose();
        _pool.Dispose();
    }

    /// <summary>没有像素数据的帧。</summary>
    private sealed class ForeignFrame : Core.Ports.IFrameLease
    {
        /// <inheritdoc />
        public long FrameId => 1;

        /// <inheritdoc />
        public double CapturedAt => 0;

        /// <inheritdoc />
        public double CapturedAtUnix => 0;

        /// <inheritdoc />
        public int Width => 1;

        /// <inheritdoc />
        public int Height => 1;

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
