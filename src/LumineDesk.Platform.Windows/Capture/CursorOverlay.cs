using LumineDesk.Platform.Windows.Native;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 把鼠标指针画到帧上（BitBlt、DWM 模式截不到指针；原版以 cursor_capture=True 截图，模型看到的画面带指针）。
/// 把指针所在区域复制到一个小的 32 位 DIB，用 DrawIconEx 绘制（由 GDI 处理透明、单色反色等各类指针），再复制回帧。
/// 指针隐藏时不画。只在截图线程上使用。
/// </summary>
internal sealed class CursorOverlay : IDisposable
{
    /// <summary>每种指针的热点和尺寸，按句柄缓存（GetIconInfo 每次都会创建位图）。</summary>
    private readonly Dictionary<nint, (int HotspotX, int HotspotY, int Width, int Height)> _shapes = [];

    /// <summary>绘制用的内存 DC。</summary>
    private readonly nint _dc = Gdi32.CreateCompatibleDC(0);

    /// <summary>绘制用的 DIB。</summary>
    private nint _bitmap;

    /// <summary>DIB 像素。</summary>
    private nint _bits;

    /// <summary>选入 DIB 前 DC 中原有的位图。</summary>
    private nint _previousBitmap;

    /// <summary>DIB 宽度。</summary>
    private int _width;

    /// <summary>DIB 高度。</summary>
    private int _height;

    /// <summary>
    /// 把当前指针画到帧上。
    /// </summary>
    /// <param name="frame">客户区画面。</param>
    /// <param name="clientLeft">客户区左上角的屏幕 X（物理像素）。</param>
    /// <param name="clientTop">客户区左上角的屏幕 Y（物理像素）。</param>
    public unsafe void Draw(FrameBuffer frame, int clientLeft, int clientTop)
    {
        var info = new CursorInfo { Size = (uint)sizeof(CursorInfo) };
        if (!User32.GetCursorInfo(ref info) || (info.Flags & User32.CursorShowing) == 0 || info.Cursor == 0)
        {
            return;
        }

        if (GetShape(info.Cursor) is not { } shape)
        {
            return;
        }

        // 指针左上角在帧中的位置，以及与帧相交的部分。
        var x = info.ScreenPosition.X - shape.HotspotX - clientLeft;
        var y = info.ScreenPosition.Y - shape.HotspotY - clientTop;
        var left = Math.Max(0, x);
        var top = Math.Max(0, y);
        var right = Math.Min(frame.Width, x + shape.Width);
        var bottom = Math.Min(frame.Height, y + shape.Height);
        if (left >= right || top >= bottom)
        {
            return;
        }

        EnsureBitmap(shape.Width, shape.Height);
        var rowBytes = (right - left) * 4;
        var dibStride = _width * 4;
        for (var row = top; row < bottom; row++)
        {
            var source = frame.Data + (nint)row * frame.Stride + left * 4;
            var target = _bits + (nint)(row - y) * dibStride + (left - x) * 4;
            Buffer.MemoryCopy((void*)source, (void*)target, rowBytes, rowBytes);
        }

        User32.DrawIconEx(_dc, 0, 0, info.Cursor, shape.Width, shape.Height, 0, 0, User32.DiNormal);
        Gdi32.GdiFlush();

        for (var row = top; row < bottom; row++)
        {
            var source = _bits + (nint)(row - y) * dibStride + (left - x) * 4;
            var target = frame.Data + (nint)row * frame.Stride + left * 4;
            Buffer.MemoryCopy((void*)source, (void*)target, rowBytes, rowBytes);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        ReleaseBitmap();
        Gdi32.DeleteDC(_dc);
    }

    /// <summary>读取指针的热点和尺寸。</summary>
    private unsafe (int HotspotX, int HotspotY, int Width, int Height)? GetShape(nint cursor)
    {
        if (_shapes.TryGetValue(cursor, out var cached))
        {
            return cached;
        }

        if (!User32.GetIconInfo(cursor, out var icon))
        {
            return null;
        }

        try
        {
            BitmapData bitmap;
            if (icon.ColorBitmap != 0)
            {
                if (Gdi32.GetObject(icon.ColorBitmap, sizeof(BitmapData), &bitmap) == 0)
                {
                    return null;
                }
            }
            else
            {
                // 单色指针：掩码位图上半是 AND 掩码、下半是 XOR 掩码。
                if (Gdi32.GetObject(icon.MaskBitmap, sizeof(BitmapData), &bitmap) == 0)
                {
                    return null;
                }

                bitmap.Height /= 2;
            }

            var shape = ((int)icon.HotspotX, (int)icon.HotspotY, bitmap.Width, bitmap.Height);
            _shapes[cursor] = shape;
            return shape;
        }
        finally
        {
            if (icon.MaskBitmap != 0)
            {
                Gdi32.DeleteObject(icon.MaskBitmap);
            }

            if (icon.ColorBitmap != 0)
            {
                Gdi32.DeleteObject(icon.ColorBitmap);
            }
        }
    }

    /// <summary>保证 DIB 与指针尺寸一致。</summary>
    private unsafe void EnsureBitmap(int width, int height)
    {
        if (_bitmap != 0 && _width == width && _height == height)
        {
            return;
        }

        ReleaseBitmap();
        var header = new BitmapInfoHeader
        {
            Size = (uint)sizeof(BitmapInfoHeader),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
        };
        _bitmap = Gdi32.CreateDIBSection(_dc, &header, 0, out _bits, 0, 0);
        if (_bitmap == 0)
        {
            throw new InvalidOperationException("Failed to create the cursor bitmap");
        }

        _previousBitmap = Gdi32.SelectObject(_dc, _bitmap);
        _width = width;
        _height = height;
    }

    /// <summary>释放 DIB。</summary>
    private void ReleaseBitmap()
    {
        if (_bitmap == 0)
        {
            return;
        }

        Gdi32.SelectObject(_dc, _previousBitmap);
        Gdi32.DeleteObject(_bitmap);
        _bitmap = 0;
        _bits = 0;
    }
}
