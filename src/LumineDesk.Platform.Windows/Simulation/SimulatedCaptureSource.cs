using System.Runtime.InteropServices;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Capture;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Platform.Windows.Simulation;

/// <summary>
/// 模拟截图器：以 30 帧/秒生成 1920×1080 的 BGRA 画面（天空、地面和随视角平移的条纹），
/// 走与真实截图器相同的帧缓冲池和租借流程，编码、帧龄、画面签名等后续环节与真实运行一致。
/// </summary>
public sealed class SimulatedCaptureSource : PollingCaptureSource
{
    /// <summary>画面宽度，与真实运行要求的客户区一致。</summary>
    public const int Width = 1920;

    /// <summary>画面高度。</summary>
    public const int Height = 1080;

    /// <summary>生成帧率。</summary>
    public const double FramesPerSecond = 30;

    /// <summary>视角。</summary>
    private readonly SimulatedCamera _camera;

    /// <summary>天空的一行像素。</summary>
    private readonly uint[] _skyRow = new uint[Width];

    /// <summary>地面的一行像素。</summary>
    private readonly uint[] _groundRow = new uint[Width];

    /// <summary>已生成的帧数，用于云层漂移。</summary>
    private long _frames;

    /// <summary>创建并启动模拟截图。</summary>
    public SimulatedCaptureSource(SimulatedCamera camera, IClock clock, ILogger<SimulatedCaptureSource> logger)
        : base(0, FramesPerSecond, clock, logger)
    {
        _camera = camera;
        Start();
    }

    /// <inheritdoc />
    protected override bool CaptureOnce()
    {
        // 1. 按视角计算两种行：地面条纹随水平视角平移，云层另外随时间缓慢漂移。
        var yaw = _camera.Yaw / 2;
        var drift = _frames++;
        FillRow(_skyRow, yaw / 3 + drift, 240, 0xFF87CEEBu, 0xFFA0DCF5u);
        FillRow(_groundRow, yaw, 160, 0xFF3C8C46u, 0xFF32783Au);

        // 2. 地平线随垂直视角移动，逐行复制到池化缓冲。
        var horizon = Math.Clamp(Height / 2 + (int)Math.Clamp(_camera.Pitch / 4, -400, 400), 80, Height - 80);
        var buffer = Pool.Rent(Width, Height);
        try
        {
            var pixels = MemoryMarshal.Cast<byte, uint>(buffer.Pixels);
            for (var y = 0; y < Height; y++)
            {
                (y < horizon ? _skyRow : _groundRow).CopyTo(pixels.Slice(y * Width, Width));
            }
        }
        catch
        {
            buffer.Release();
            throw;
        }

        Publish(buffer);
        return true;
    }

    /// <inheritdoc />
    protected override void ReleaseResources()
    {
    }

    /// <summary>用两种颜色的竖条填充一行，条宽 <paramref name="band"/> 像素，整体平移 <paramref name="offset"/>。</summary>
    private static void FillRow(uint[] row, long offset, int band, uint color, uint alternate)
    {
        for (var x = 0; x < row.Length; x++)
        {
            var position = (x + offset) % (band * 2);
            row[x] = (position < 0 ? position + band * 2 : position) < band ? color : alternate;
        }
    }
}
