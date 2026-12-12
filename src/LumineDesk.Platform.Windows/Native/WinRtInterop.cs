using System.Runtime.InteropServices;

namespace LumineDesk.Platform.Windows.Native;

/// <summary>WinRT 与 Direct3D 的互操作入口（combase.dll、d3d11.dll）。</summary>
internal static partial class WinRtInterop
{
    /// <summary>IGraphicsCaptureItemInterop。</summary>
    public static readonly Guid GraphicsCaptureItemInteropId = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");

    /// <summary>IGraphicsCaptureItem。</summary>
    public static readonly Guid GraphicsCaptureItemId = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");

    /// <summary>IDirect3DDxgiInterfaceAccess。</summary>
    public static readonly Guid DxgiInterfaceAccessId = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");

    /// <summary>ID3D11Texture2D。</summary>
    public static readonly Guid D3D11Texture2DId = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");

    /// <summary>创建 HSTRING。</summary>
    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int WindowsCreateString(string source, int length, out nint hstring);

    /// <summary>释放 HSTRING。</summary>
    [LibraryImport("combase.dll")]
    public static partial int WindowsDeleteString(nint hstring);

    /// <summary>取得运行时类的激活工厂，可以直接请求互操作接口。</summary>
    [LibraryImport("combase.dll")]
    public static partial int RoGetActivationFactory(nint classId, in Guid interfaceId, out nint factory);

    /// <summary>增加进程的 MTA 引用，未初始化 COM 的线程隐式属于 MTA。</summary>
    [LibraryImport("combase.dll")]
    public static partial int CoIncrementMTAUsage(out nint cookie);

    /// <summary>把 DXGI 设备包装为 WinRT 的 IDirect3DDevice。</summary>
    [LibraryImport("d3d11.dll")]
    public static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);
}
