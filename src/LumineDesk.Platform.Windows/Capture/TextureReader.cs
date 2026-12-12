using System.Diagnostics;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 在 GPU 上把客户区裁到 staging 纹理，再映射并复制一次到池化缓冲。调用方保证串行使用。
/// </summary>
internal sealed class TextureReader : IDisposable
{
    /// <summary>设备。</summary>
    private readonly ID3D11Device _device;

    /// <summary>staging 纹理，尺寸随客户区变化。</summary>
    private ID3D11Texture2D? _staging;

    /// <summary>创建读取器。</summary>
    public TextureReader(ID3D11Device device)
    {
        _device = device;
    }

    /// <summary>
    /// 复制源纹理中的一块区域到新缓冲。区域超出源纹理时返回 null。
    /// </summary>
    /// <param name="source">源纹理（BGRA8）。</param>
    /// <param name="left">区域左边在源纹理中的位置。</param>
    /// <param name="top">区域上边在源纹理中的位置。</param>
    /// <param name="width">宽度。</param>
    /// <param name="height">高度。</param>
    /// <param name="pool">缓冲池。</param>
    /// <param name="timing">成功回读的 CPU 侧阶段计时；区域无效时为默认值。</param>
    public FrameBuffer? Read(ID3D11Texture2D source, int left, int top, int width, int height, FrameBufferPool pool,
        out FrameReadbackTiming timing)
    {
        timing = default;
        var description = source.Description;
        if (left < 0 || top < 0 || width <= 0 || height <= 0
            || left + width > description.Width || top + height > description.Height)
        {
            return null;
        }

        EnsureStaging(width, height);
        var context = _device.ImmediateContext;
        // 先租借缓冲，避免租借失败时留下已映射的 staging 纹理，也缩短映射占用时间。
        var buffer = pool.Rent(width, height);
        try
        {
            var started = Stopwatch.GetTimestamp();
            context.CopySubresourceRegion(_staging!, 0, 0, 0, 0, source, 0,
                new Box(left, top, 0, left + width, top + height, 1));
            var submitted = Stopwatch.GetTimestamp();

            // Map 可能同步等待 GPU；单独计时，不能把提交调用的耗时当作 GPU 执行耗时。
            var mapped = context.Map(_staging!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            var mappedAt = Stopwatch.GetTimestamp();
            try
            {
                CaptureSourceCopy.CopyRows(mapped.DataPointer, (int)mapped.RowPitch, buffer);
                var copied = Stopwatch.GetTimestamp();
                timing = new FrameReadbackTiming(
                    Stopwatch.GetElapsedTime(started, submitted).TotalMilliseconds,
                    Stopwatch.GetElapsedTime(submitted, mappedAt).TotalMilliseconds,
                    Stopwatch.GetElapsedTime(mappedAt, copied).TotalMilliseconds);
            }
            finally
            {
                context.Unmap(_staging!, 0);
            }

            return buffer;
        }
        catch
        {
            buffer.Release();
            throw;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _staging?.Dispose();
        _staging = null;
    }

    /// <summary>准备与区域同尺寸的 staging 纹理。</summary>
    private void EnsureStaging(int width, int height)
    {
        if (_staging is not null && _staging.Description.Width == width && _staging.Description.Height == height)
        {
            return;
        }

        _staging?.Dispose();
        _staging = _device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.Read,
            MiscFlags = ResourceOptionFlags.None,
        });
    }
}
