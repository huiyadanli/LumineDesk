using System.Runtime.InteropServices;
using LumineDesk.Platform.Windows.Native;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace LumineDesk.Platform.Windows.Capture;

/// <summary>
/// 创建 D3D11 设备，并与 WinRT 的 IDirect3DDevice / IDirect3DSurface 互转。
/// </summary>
internal static class D3D11Devices
{
    /// <summary>支持的特性级别。</summary>
    private static readonly FeatureLevel[] FeatureLevels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0];

    /// <summary>创建支持 BGRA 的硬件设备。</summary>
    public static ID3D11Device CreateDevice()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, FeatureLevels,
            out ID3D11Device? device).CheckError();
        return device!;
    }

    /// <summary>把 D3D11 设备包装为 WinRT 的 IDirect3DDevice（WGC 需要）。</summary>
    public static IDirect3DDevice CreateWinRtDevice(ID3D11Device device)
    {
        using var dxgiDevice = device.QueryInterface<IDXGIDevice>();
        Marshal.ThrowExceptionForHR(WinRtInterop.CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.NativePointer, out var pointer));
        try
        {
            return MarshalInterface<IDirect3DDevice>.FromAbi(pointer);
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }

    /// <summary>取出 WinRT 表面背后的 D3D11 纹理，调用方负责释放。</summary>
    public static unsafe ID3D11Texture2D GetTexture(IDirect3DSurface surface)
    {
        var surfacePointer = ((IWinRTObject)surface).NativeObject.ThisPtr;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(surfacePointer, in WinRtInterop.DxgiInterfaceAccessId, out var access));
        try
        {
            // IDirect3DDxgiInterfaceAccess::GetInterface 是 IUnknown 之后的第一个方法。
            var getInterface = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(nint**)access)[3];
            var textureId = WinRtInterop.D3D11Texture2DId;
            nint texture;
            Marshal.ThrowExceptionForHR(getInterface(access, &textureId, &texture));
            return new ID3D11Texture2D(texture);
        }
        finally
        {
            Marshal.Release(access);
        }
    }
}
