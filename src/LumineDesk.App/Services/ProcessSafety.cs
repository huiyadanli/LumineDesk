using LumineDesk.Platform.Windows.Guard;
using LumineDesk.Platform.Windows.Window;
using Microsoft.Extensions.Logging;

namespace LumineDesk.App.Services;

/// <summary>
/// 进程级的兜底：启动时还原上次异常退出遗留的指针设置；进程退出或崩溃时解除鼠标范围限制并还原指针设置。
/// 正常结束的会话已经自行还原，这里重复执行也没有副作用。
/// </summary>
public sealed class ProcessSafety
{
    /// <summary>指针设置守护。</summary>
    private readonly MousePrecisionGuard _mouse;

    /// <summary>日志。</summary>
    private readonly ILogger<ProcessSafety> _logger;

    /// <summary>创建兜底处理。</summary>
    public ProcessSafety(MousePrecisionGuard mouse, ILogger<ProcessSafety> logger)
    {
        _mouse = mouse;
        _logger = logger;
    }

    /// <summary>还原遗留的指针设置，并挂上进程退出和未处理异常的处理。</summary>
    public void Install()
    {
        RestoreMouseSettings();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Restore();
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            _logger.LogCritical(args.ExceptionObject as Exception, "Unhandled exception");
            Restore();
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _logger.LogError(args.Exception, "Unobserved task exception");
            args.SetObserved();
        };
    }

    /// <summary>解除鼠标范围限制并还原指针设置。</summary>
    public void Restore()
    {
        Win32GameWindow.Release();
        RestoreMouseSettings();
    }

    /// <summary>按备份文件还原指针设置。</summary>
    private void RestoreMouseSettings()
    {
        try
        {
            _mouse.RestorePendingBackup();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Cannot restore pointer settings: {Message}", exception.Message);
        }
    }
}
