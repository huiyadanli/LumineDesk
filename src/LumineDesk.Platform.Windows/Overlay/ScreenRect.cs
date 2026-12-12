namespace LumineDesk.Platform.Windows.Overlay;

/// <summary>屏幕上的矩形（物理像素）。</summary>
/// <param name="Left">左。</param>
/// <param name="Top">上。</param>
/// <param name="Width">宽。</param>
/// <param name="Height">高。</param>
public readonly record struct ScreenRect(int Left, int Top, int Width, int Height)
{
    /// <summary>右边界（不含）。</summary>
    public int Right => Left + Width;

    /// <summary>下边界（不含）。</summary>
    public int Bottom => Top + Height;
}
