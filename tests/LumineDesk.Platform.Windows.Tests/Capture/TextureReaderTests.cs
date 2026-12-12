using LumineDesk.Platform.Windows.Capture;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace LumineDesk.Platform.Windows.Tests.Capture;

/// <summary>用 Windows 软件 D3D11 设备验证真实 Copy/Map/Unmap 路径，无需交互式桌面或硬件 GPU。</summary>
public class TextureReaderTests
{
    /// <summary>裁剪、带行填充的回读和计时正确；租借失败后读取器仍可继续使用。</summary>
    [Fact]
    public unsafe void Read_CropsPixelsAndRecoversAfterPoolRentFailure()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport,
            [FeatureLevel.Level_11_0], out ID3D11Device? created).CheckError();
        using var device = created!;
        using var reader = new TextureReader(device);
        using var pool = new FrameBufferPool();
        const int width = 32;
        const int height = 16;
        var pixels = Enumerable.Range(0, width * height * 4).Select(i => (byte)(i * 17 + i / 13)).ToArray();
        fixed (byte* data = pixels)
        {
            var initialData = new SubresourceData((nint)data, width * 4, 0);
            using var texture = device.CreateTexture2D(new Texture2DDescription
            {
                Width = width,
                Height = height,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
            }, initialData);

            Assert.Null(reader.Read(texture, width, 0, 1, 1, pool, out var invalidTiming));
            Assert.Equal(default, invalidTiming);

            // 不同尺寸交替，既覆盖 staging 重建，也覆盖 staging 复用。
            foreach (var (cropWidth, cropHeight) in new[] { (13, 7), (9, 3), (9, 3) })
            {
                var buffer = reader.Read(texture, 3, 5, cropWidth, cropHeight, pool, out var timing)!;
                try
                {
                    Assert.True(double.IsFinite(timing.GpuCopySubmitMs) && timing.GpuCopySubmitMs >= 0);
                    Assert.True(double.IsFinite(timing.MapWaitMs) && timing.MapWaitMs >= 0);
                    Assert.True(double.IsFinite(timing.CpuCopyMs) && timing.CpuCopyMs >= 0);
                    for (var y = 0; y < cropHeight; y++)
                    {
                        Assert.True(pixels.AsSpan(((y + 5) * width + 3) * 4, cropWidth * 4)
                            .SequenceEqual(buffer.Pixels.Slice(y * buffer.Stride, cropWidth * 4)));
                    }
                }
                finally
                {
                    buffer.Release();
                }

                using var disposedPool = new FrameBufferPool();
                disposedPool.Dispose();
                Assert.Throws<ObjectDisposedException>(() =>
                    reader.Read(texture, 3, 5, cropWidth, cropHeight, disposedPool, out _));
            }
        }
    }
}
