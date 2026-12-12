using System.Runtime.InteropServices;
using LumineDesk.Platform.Windows.Imaging;
using OpenCvSharp;

namespace LumineDesk.Platform.Windows.Tests.Imaging;

/// <summary>验证本地 C ABI 的行步长、借用输出和原生异常边界。</summary>
public sealed class OpenCvNativeTests
{
    /// <summary>带行填充和随机 Alpha 的截图，经本地接口处理后仍与独立 OpenCV 完全相同。</summary>
    [Theory]
    [InlineData(641, 359, 320, 179)]
    [InlineData(65, 49, 65, 49)]
    public unsafe void PaddedRows_MatchIndependentOpenCv(int width, int height, int targetWidth, int targetHeight)
    {
        var stride = width * 4 + 28;
        var pixels = new byte[stride * height];
        new Random(13).NextBytes(pixels);
        using var workspace = new OpenCvWorkspace();
        fixed (byte* source = pixels)
        {
            using var original = Mat.FromPixelData(height, width, MatType.CV_8UC4, (nint)source, stride);
            using var resized = new Mat();
            using var expectedBgr = new Mat();
            Cv2.Resize(original, resized, new Size(targetWidth, targetHeight), 0, 0, InterpolationFlags.Linear);
            Cv2.CvtColor(resized, expectedBgr, ColorConversionCodes.BGRA2BGR);
            var expected = new byte[targetWidth * targetHeight * 3];
            Marshal.Copy(expectedBgr.Data, expected, 0, expected.Length);

            Assert.Equal(0, OpenCvNative.Preprocess(workspace, (nint)source, width, height, (nuint)stride,
                targetWidth, targetHeight, out var data, out var outputStride));
            var actual = new byte[expected.Length];
            for (var y = 0; y < targetHeight; y++)
            {
                Marshal.Copy(data + (nint)((nuint)y * outputStride), actual, y * targetWidth * 3, targetWidth * 3);
            }

            Assert.Equal(expected, actual);
            Assert.True(Cv2.ImEncode(".jpg", expectedBgr, out var expectedJpeg));
            Assert.Equal(0, OpenCvNative.Encode(workspace, out var jpeg, out var length));
            var actualJpeg = new byte[length];
            Marshal.Copy(jpeg, actualJpeg, 0, length);
            Assert.Equal(expectedJpeg, actualJpeg);
        }
    }

    /// <summary>OpenCV 断言返回错误信息，不让 C++ 异常越界或影响后续有效调用。</summary>
    [Fact]
    public unsafe void NativeFailure_ReturnsErrorAndWorkspaceCanRecover()
    {
        using var workspace = new OpenCvWorkspace();
        Assert.NotEqual(0, OpenCvNative.Preprocess(workspace, 0, 0, 0, 0, 1, 1, out _, out _));
        Assert.False(string.IsNullOrWhiteSpace(Marshal.PtrToStringUTF8(OpenCvNative.Error(workspace))));
        byte* pixel = stackalloc byte[] { 11, 22, 33, 255 };
        Assert.Equal(0, OpenCvNative.Preprocess(workspace, (nint)pixel, 1, 1, 4, 1, 1, out _, out _));
        Assert.Equal(string.Empty, Marshal.PtrToStringUTF8(OpenCvNative.Error(workspace)));
        Assert.Equal(0, OpenCvNative.Encode(workspace, out _, out var length));
        Assert.True(length > 0);
    }
}
