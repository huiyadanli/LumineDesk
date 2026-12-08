using System.Diagnostics;
using System.IO;

namespace LumineDesk.App.Services;

/// <summary>在资源管理器中打开文件夹（日志页的“打开文件夹”按钮）。</summary>
public sealed class FolderLauncher
{
    /// <summary>打开文件夹，不存在时先创建。</summary>
    /// <param name="path">文件夹的绝对路径。</param>
    public void Open(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }
}
