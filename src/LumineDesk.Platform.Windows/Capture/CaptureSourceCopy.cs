namespace LumineDesk.Platform.Windows.Capture;

/// <summary>像素复制。</summary>
internal static class CaptureSourceCopy
{
    /// <summary>按行复制像素到缓冲，两边行宽相同时一次复制。</summary>
    public static unsafe void CopyRows(nint source, int sourcePitch, FrameBuffer destination)
    {
        var rowBytes = destination.Width * 4;
        if (sourcePitch == destination.Stride)
        {
            Buffer.MemoryCopy((void*)source, (void*)destination.Data, destination.Length, (long)rowBytes * destination.Height);
            return;
        }

        for (var row = 0; row < destination.Height; row++)
        {
            Buffer.MemoryCopy((void*)(source + (nint)row * sourcePitch), (void*)(destination.Data + (nint)row * destination.Stride),
                rowBytes, rowBytes);
        }
    }
}
