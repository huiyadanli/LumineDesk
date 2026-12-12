using System.Runtime.InteropServices;

namespace LumineDesk.Platform.Windows.Native;

/// <summary>shcore.dll。</summary>
internal static partial class ShCore
{
    /// <summary>MDT_EFFECTIVE_DPI，包含用户在显示设置中选择的缩放比例。</summary>
    public const int EffectiveDpi = 0;

    /// <summary>读取显示器两轴的 DPI，返回 HRESULT。</summary>
    [LibraryImport("shcore.dll")]
    public static partial int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
}
