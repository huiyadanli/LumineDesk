using System.Collections.Concurrent;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 帧缓冲池：按尺寸复用缓冲，最多保留 <see cref="MaxRetained"/> 个空闲缓冲，尺寸变化时丢弃旧尺寸的缓冲。
/// </summary>
public sealed class FrameBufferPool : IDisposable
{
    /// <summary>最多保留的空闲缓冲数。</summary>
    public const int MaxRetained = 4;

    /// <summary>空闲缓冲。</summary>
    private readonly ConcurrentBag<FrameBuffer> _free = [];

    /// <summary>是否已释放。</summary>
    private volatile bool _disposed;

    /// <summary>取出一个指定尺寸的缓冲，引用计数为 1。</summary>
    public FrameBuffer Rent(int width, int height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        while (_free.TryTake(out var buffer))
        {
            if (buffer.Width == width && buffer.Height == height)
            {
                buffer.Reset();
                return buffer;
            }

            buffer.Free();
        }

        var created = new FrameBuffer(this, width, height);
        created.Reset();
        return created;
    }

    /// <summary>归还缓冲；池已释放或空闲缓冲过多时直接释放内存。</summary>
    internal void Return(FrameBuffer buffer)
    {
        if (_disposed || _free.Count >= MaxRetained)
        {
            buffer.Free();
            return;
        }

        _free.Add(buffer);
        if (_disposed && _free.TryTake(out var late))
        {
            late.Free();
        }
    }

    /// <summary>释放全部空闲缓冲；仍被租借的缓冲在归还时释放。</summary>
    public void Dispose()
    {
        _disposed = true;
        while (_free.TryTake(out var buffer))
        {
            buffer.Free();
        }
    }
}
