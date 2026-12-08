namespace LumineDesk.Platform.Windows.Imaging.Jpeg;

/// <summary>JPEG 编码器接受的像素格式，字节顺序与 OpenCV 的 Mat 相同。</summary>
public enum JpegPixelFormat
{
    /// <summary>每像素 3 字节：B、G、R（OpenCV 的 CV_8UC3）。</summary>
    Bgr24,

    /// <summary>每像素 4 字节：B、G、R、A，A 不参与编码（OpenCV 的 CV_8UC4，libjpeg 的 JCS_EXT_BGRX）。</summary>
    Bgra32,
}
