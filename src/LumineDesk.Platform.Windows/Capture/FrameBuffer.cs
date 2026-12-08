using System.Runtime.InteropServices;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 池化的 BGRA 帧缓冲，带引用计数。截图器持有最新一帧的一个引用，每个租借再各持有一个；
/// 引用归零时回到缓冲池，不需要复制帧就能把同一帧交给多个读取方。
/// </summary>
public sealed unsafe class FrameBuffer : IPixelFrame
{
    /// <summary>所属缓冲池。</summary>
    private readonly FrameBufferPool _pool;

    /// <summary>引用计数。</summary>
    private int _references;

    /// <summary>分配缓冲。</summary>
    internal FrameBuffer(FrameBufferPool pool, int width, int height)
    {
        _pool = pool;
        Width = width;
        Height = height;
        Stride = width * 4;
        Data = (nint)NativeMemory.AlignedAlloc((nuint)(Stride * height), 64);
    }

    /// <inheritdoc />
    public nint Data { get; private set; }

    /// <inheritdoc />
    public int Stride { get; }

    /// <inheritdoc />
    public int Width { get; }

    /// <inheritdoc />
    public int Height { get; }

    /// <summary>像素数据的字节数。</summary>
    public int Length => Stride * Height;

    /// <summary>以可写 Span 访问（只有写入方在发布前使用）。</summary>
    public Span<byte> Pixels => new((void*)Data, Length);

    /// <summary>从池中取出时把引用计数设为 1。</summary>
    internal void Reset() => Volatile.Write(ref _references, 1);

    /// <summary>增加一个引用。</summary>
    public void AddReference() => Interlocked.Increment(ref _references);

    /// <summary>释放一个引用，归零时回到缓冲池。</summary>
    public void Release()
    {
        var remaining = Interlocked.Decrement(ref _references);
        if (remaining == 0)
        {
            _pool.Return(this);
        }
        else if (remaining < 0)
        {
            throw new InvalidOperationException("Frame buffer released more times than it was referenced");
        }
    }

    /// <summary>释放非托管内存（只由缓冲池调用）。</summary>
    internal void Free()
    {
        if (Data != 0)
        {
            NativeMemory.AlignedFree((void*)Data);
            Data = 0;
        }
    }
}
