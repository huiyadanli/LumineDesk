using System.Runtime.InteropServices;

namespace LumineDesk.Platform.Windows.Native;

// Win32 结构体，字段布局与 Windows SDK 一致。

/// <summary>矩形（RECT）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Rect
{
    /// <summary>左。</summary>
    public int Left;

    /// <summary>上。</summary>
    public int Top;

    /// <summary>右。</summary>
    public int Right;

    /// <summary>下。</summary>
    public int Bottom;

    /// <summary>创建矩形。</summary>
    public Rect(int left, int top, int right, int bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    /// <summary>宽度。</summary>
    public readonly int Width => Right - Left;

    /// <summary>高度。</summary>
    public readonly int Height => Bottom - Top;

    /// <inheritdoc />
    public override readonly string ToString() => $"({Left},{Top})-({Right},{Bottom})";
}

/// <summary>点（POINT）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Point
{
    /// <summary>X。</summary>
    public int X;

    /// <summary>Y。</summary>
    public int Y;
}

/// <summary>鼠标输入（MOUSEINPUT）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MouseInput
{
    /// <summary>X 移动量。</summary>
    public int Dx;

    /// <summary>Y 移动量。</summary>
    public int Dy;

    /// <summary>滚轮量。</summary>
    public int MouseData;

    /// <summary>MOUSEEVENTF_* 标志。</summary>
    public uint Flags;

    /// <summary>时间戳，0 表示由系统填写。</summary>
    public uint Time;

    /// <summary>附加信息。</summary>
    public nuint ExtraInfo;
}

/// <summary>键盘输入（KEYBDINPUT）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct KeyboardInput
{
    /// <summary>虚拟键码，扫描码模式下为 0。</summary>
    public ushort VirtualKey;

    /// <summary>扫描码。</summary>
    public ushort ScanCode;

    /// <summary>KEYEVENTF_* 标志。</summary>
    public uint Flags;

    /// <summary>时间戳。</summary>
    public uint Time;

    /// <summary>附加信息。</summary>
    public nuint ExtraInfo;
}

/// <summary>SendInput 的输入（INPUT），x64 下大小为 40 字节。</summary>
[StructLayout(LayoutKind.Explicit)]
internal struct InputRecord
{
    /// <summary>INPUT_MOUSE = 0，INPUT_KEYBOARD = 1。</summary>
    [FieldOffset(0)]
    public uint Type;

    /// <summary>鼠标输入。</summary>
    [FieldOffset(8)]
    public MouseInput Mouse;

    /// <summary>键盘输入。</summary>
    [FieldOffset(8)]
    public KeyboardInput Keyboard;
}

/// <summary>低级鼠标钩子数据（MSLLHOOKSTRUCT）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MouseHookData
{
    /// <summary>指针位置。</summary>
    public Point Point;

    /// <summary>滚轮等数据。</summary>
    public uint MouseData;

    /// <summary>LLMHF_* 标志。</summary>
    public uint Flags;

    /// <summary>时间戳。</summary>
    public uint Time;

    /// <summary>附加信息。</summary>
    public nuint ExtraInfo;
}

/// <summary>消息（MSG）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Message
{
    /// <summary>窗口。</summary>
    public nint Window;

    /// <summary>消息号。</summary>
    public uint Id;

    /// <summary>wParam。</summary>
    public nuint WParam;

    /// <summary>lParam。</summary>
    public nint LParam;

    /// <summary>时间。</summary>
    public uint Time;

    /// <summary>位置。</summary>
    public Point Point;

    /// <summary>私有字段。</summary>
    public uint Private;
}

/// <summary>指针信息（CURSORINFO）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CursorInfo
{
    /// <summary>结构大小。</summary>
    public uint Size;

    /// <summary>CURSOR_SHOWING 等标志。</summary>
    public uint Flags;

    /// <summary>指针句柄。</summary>
    public nint Cursor;

    /// <summary>屏幕坐标（物理像素）。</summary>
    public Point ScreenPosition;
}

/// <summary>图标信息（ICONINFO）。调用方负责删除两个位图。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct IconInfo
{
    /// <summary>是否为图标（否则为指针）。</summary>
    public int IsIcon;

    /// <summary>热点 X。</summary>
    public uint HotspotX;

    /// <summary>热点 Y。</summary>
    public uint HotspotY;

    /// <summary>掩码位图。</summary>
    public nint MaskBitmap;

    /// <summary>彩色位图，单色指针为 0。</summary>
    public nint ColorBitmap;
}

/// <summary>位图信息（BITMAP）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BitmapData
{
    /// <summary>类型。</summary>
    public int Type;

    /// <summary>宽度。</summary>
    public int Width;

    /// <summary>高度。</summary>
    public int Height;

    /// <summary>每行字节数。</summary>
    public int WidthBytes;

    /// <summary>平面数。</summary>
    public ushort Planes;

    /// <summary>每像素位数。</summary>
    public ushort BitsPerPixel;

    /// <summary>像素数据。</summary>
    public nint Bits;
}

/// <summary>位图头（BITMAPINFOHEADER）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BitmapInfoHeader
{
    /// <summary>结构大小。</summary>
    public uint Size;

    /// <summary>宽度。</summary>
    public int Width;

    /// <summary>高度，负数表示自上而下。</summary>
    public int Height;

    /// <summary>平面数，固定为 1。</summary>
    public ushort Planes;

    /// <summary>每像素位数。</summary>
    public ushort BitCount;

    /// <summary>压缩方式，BI_RGB = 0。</summary>
    public uint Compression;

    /// <summary>图像大小。</summary>
    public uint SizeImage;

    /// <summary>水平分辨率。</summary>
    public int XPelsPerMeter;

    /// <summary>垂直分辨率。</summary>
    public int YPelsPerMeter;

    /// <summary>调色板颜色数。</summary>
    public uint ClrUsed;

    /// <summary>重要颜色数。</summary>
    public uint ClrImportant;
}

/// <summary>FLASHWINFO。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FlashInfo
{
    /// <summary>结构大小。</summary>
    public uint Size;

    /// <summary>窗口句柄。</summary>
    public nint Window;

    /// <summary>FLASHW_* 标志。</summary>
    public uint Flags;

    /// <summary>闪烁次数。</summary>
    public uint Count;

    /// <summary>闪烁间隔（毫秒），0 表示默认。</summary>
    public uint Timeout;
}
