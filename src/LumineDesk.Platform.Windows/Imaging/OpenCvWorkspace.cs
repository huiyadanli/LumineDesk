using Microsoft.Win32.SafeHandles;

namespace LumineDesk.Platform.Windows.Imaging;

/// <summary>拥有 OpenCV 工作区，在会话结束或异常收尾时释放原生缓冲。</summary>
internal sealed class OpenCvWorkspace : SafeHandleZeroOrMinusOneIsInvalid
{
    /// <summary>创建独立工作区，不持有或复制截图帧。</summary>
    internal OpenCvWorkspace() : base(ownsHandle: true)
    {
        SetHandle(OpenCvNative.Create());
        if (IsInvalid)
        {
            throw new OutOfMemoryException("Failed to allocate OpenCV workspace");
        }
    }

    /// <inheritdoc />
    protected override bool ReleaseHandle()
    {
        OpenCvNative.Destroy(handle);
        return true;
    }
}
