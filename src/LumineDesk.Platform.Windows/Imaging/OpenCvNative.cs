using System.Runtime.InteropServices;

namespace LumineDesk.Platform.Windows.Imaging;

/// <summary>裁剪版 OpenCV 的薄 C ABI；图像算法由原生 OpenCV 实现。</summary>
internal static partial class OpenCvNative
{
    /// <summary>本地编译并随程序分发的原生库。</summary>
    private const string Library = "LumineDesk.OpenCv";

    /// <summary>创建复用工作区，失败时返回空指针。</summary>
    [LibraryImport(Library, EntryPoint = "ld_cv_create")]
    internal static partial nint Create();

    /// <summary>释放工作区；仅供安全句柄调用。</summary>
    [LibraryImport(Library, EntryPoint = "ld_cv_destroy")]
    internal static partial void Destroy(nint workspace);

    /// <summary>取得当前工作区的 UTF-8 错误信息，地址在下次操作前有效。</summary>
    [LibraryImport(Library, EntryPoint = "ld_cv_error")]
    internal static partial nint Error(OpenCvWorkspace workspace);

    /// <summary>按需线性缩放并转为 BGR，返回工作区拥有的像素地址与步长。</summary>
    [LibraryImport(Library, EntryPoint = "ld_cv_preprocess")]
    internal static partial int Preprocess(OpenCvWorkspace workspace, nint pixels, int width, int height,
        nuint stride, int targetWidth, int targetHeight, out nint output, out nuint outputStride);

    /// <summary>用 OpenCV 默认参数编码已预处理的 BGR，输出由工作区拥有。</summary>
    [LibraryImport(Library, EntryPoint = "ld_cv_encode")]
    internal static partial int Encode(OpenCvWorkspace workspace, out nint output, out int length);

    /// <summary>区域插值缩到 20×12，按原版规则写出 240 个 BGR 均值。</summary>
    [LibraryImport(Library, EntryPoint = "ld_cv_signature")]
    internal static unsafe partial int Signature(OpenCvWorkspace workspace, nint pixels, int width, int height,
        nuint stride, int* output, int outputLength);
}
