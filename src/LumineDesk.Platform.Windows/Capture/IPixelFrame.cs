namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 一帧 BGRA 像素（每像素 4 字节，自上而下）。数据在帧释放前有效，只读。
/// </summary>
public interface IPixelFrame
{
    /// <summary>像素数据起始地址。</summary>
    nint Data { get; }

    /// <summary>每行字节数。</summary>
    int Stride { get; }

    /// <summary>宽度。</summary>
    int Width { get; }

    /// <summary>高度。</summary>
    int Height { get; }
}
