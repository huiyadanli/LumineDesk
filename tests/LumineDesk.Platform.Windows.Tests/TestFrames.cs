using LumineDesk.Platform.Windows.Capture;

namespace LumineDesk.Platform.Windows.Tests;

/// <summary>生成测试用的帧。</summary>
internal static class TestFrames
{
    /// <summary>
    /// 与 TestData/imaging_golden.json 的生成脚本相同的确定性画面（含高频纹理，能暴露插值差异）。
    /// </summary>
    public static CapturedFrame Pattern(FrameBufferPool pool, int width = 1920, int height = 1080)
    {
        var buffer = pool.Rent(width, height);
        var pixels = buffer.Pixels;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var hashed = unchecked((uint)x * 73856093u) ^ unchecked((uint)y * 19349663u);
                var offset = y * buffer.Stride + x * 4;
                pixels[offset] = (byte)((x * 3 + y * 5) & 255);
                pixels[offset + 1] = (byte)((hashed >> 8) & 255);
                pixels[offset + 2] = (byte)(((x ^ y) * 11) & 255);
                pixels[offset + 3] = 255;
            }
        }

        return new CapturedFrame(buffer, 1, 0, 0);
    }

    /// <summary>纯色画面。</summary>
    public static CapturedFrame Solid(FrameBufferPool pool, int width, int height, byte value, long frameId = 1)
    {
        var buffer = pool.Rent(width, height);
        buffer.Pixels.Fill(value);
        return new CapturedFrame(buffer, frameId, 0, 0);
    }
}
