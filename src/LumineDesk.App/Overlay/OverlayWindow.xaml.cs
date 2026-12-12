using System.Windows.Interop;
using LumineDesk.Platform.Windows.Overlay;

namespace LumineDesk.App.Overlay;

/// <summary>
/// 遮罩窗口：点击穿透、不抢焦点，允许桌面截图包含遮罩。位置由 <see cref="OverlayController"/> 以物理像素设置。
/// </summary>
public partial class OverlayWindow
{
    /// <summary>创建遮罩窗口。</summary>
    public OverlayWindow()
    {
        InitializeComponent();
    }

    /// <summary>窗口句柄，第一次显示后才有值。</summary>
    public nint Handle { get; private set; }

    /// <summary>
    /// 确保窗口句柄已创建，并在第一次显示之前设置遮罩样式。
    /// </summary>
    public void EnsureHandle()
    {
        if (Handle != 0)
        {
            return;
        }

        Handle = new WindowInteropHelper(this).EnsureHandle();
        OverlayInterop.Configure(Handle);
    }
}
