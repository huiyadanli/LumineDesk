using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using LumineDesk.Core.Ports;
using LumineDesk.Platform.Windows.Native;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Platform.Windows.Guard;

/// <summary>
/// 运行期间关闭“提高指针精确度”并把指针速度设为 10，结束时还原。
/// 只广播更改、不写注册表，即使进程崩溃，注销或重启后也会恢复；原值另存到备份文件，下次启动时先还原。
/// </summary>
public sealed class MousePrecisionGuard : ISystemMouseSettings
{
    /// <summary>SPI_GETMOUSE。</summary>
    private const uint SpiGetMouse = 0x0003;

    /// <summary>SPI_SETMOUSE。</summary>
    private const uint SpiSetMouse = 0x0004;

    /// <summary>SPI_GETMOUSESPEED。</summary>
    private const uint SpiGetMouseSpeed = 0x0070;

    /// <summary>SPI_SETMOUSESPEED。</summary>
    private const uint SpiSetMouseSpeed = 0x0071;

    /// <summary>SPIF_SENDCHANGE（不带 SPIF_UPDATEINIFILE）。</summary>
    private const uint SpifSendChange = 0x2;

    /// <summary>备份文件路径。</summary>
    private readonly string _backupPath;

    /// <summary>日志。</summary>
    private readonly ILogger _logger;

    /// <summary>创建守护。</summary>
    /// <param name="backupPath">原值的备份文件。</param>
    /// <param name="logger">日志。</param>
    public MousePrecisionGuard(string backupPath, ILogger<MousePrecisionGuard> logger)
    {
        _backupPath = backupPath;
        _logger = logger;
    }

    /// <summary>
    /// 读取当前值并备份，再改为线性设置。返回的对象在释放时还原并删除备份。
    /// </summary>
    public IDisposable Apply()
    {
        RestorePendingBackup();
        var original = Read();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_backupPath))!);
        File.WriteAllText(_backupPath, JsonSerializer.Serialize(original));
        try
        {
            Write(MouseSpeedSettings.Linear);
        }
        catch
        {
            Restore(original);
            throw;
        }

        _logger.LogInformation("Pointer precision disabled and speed set to 10 (was acceleration={Acceleration}, speed={Speed}).",
            original.Acceleration, original.Speed);
        return new Restorer(this, original);
    }

    /// <summary>上次运行异常退出、备份文件仍在时，还原其中的值并删除备份。</summary>
    public void RestorePendingBackup()
    {
        if (!File.Exists(_backupPath))
        {
            return;
        }

        try
        {
            var backup = JsonSerializer.Deserialize<MouseSpeedSettings>(File.ReadAllText(_backupPath));
            if (backup is not null)
            {
                Restore(backup);
                _logger.LogInformation("Restored pointer settings left by a previous run.");
            }
            else
            {
                File.Delete(_backupPath);
            }
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(exception, "Ignoring an unreadable pointer settings backup.");
            File.Delete(_backupPath);
        }
    }

    /// <summary>读取当前设置。</summary>
    /// <exception cref="Win32Exception">读取失败。</exception>
    public static unsafe MouseSpeedSettings Read()
    {
        var values = stackalloc int[3];
        int speed;
        if (!User32.SystemParametersInfo(SpiGetMouse, 0, values, 0)
            || !User32.SystemParametersInfo(SpiGetMouseSpeed, 0, &speed, 0))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return new MouseSpeedSettings(values[0], values[1], values[2], speed);
    }

    /// <summary>写入设置（只广播，不写注册表）。</summary>
    /// <exception cref="Win32Exception">写入失败。</exception>
    internal static unsafe void Write(MouseSpeedSettings settings)
    {
        var values = stackalloc int[3] { settings.Threshold1, settings.Threshold2, settings.Acceleration };
        // SPI_SETMOUSESPEED 的值放在 pvParam 本身。
        if (!User32.SystemParametersInfo(SpiSetMouse, 0, values, SpifSendChange)
            || !User32.SystemParametersInfo(SpiSetMouseSpeed, 0, (void*)settings.Speed, SpifSendChange))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>还原设置并删除备份。</summary>
    private void Restore(MouseSpeedSettings original)
    {
        Write(original);
        File.Delete(_backupPath);
    }

    /// <summary>释放时还原设置，只执行一次。</summary>
    private sealed class Restorer(MousePrecisionGuard guard, MouseSpeedSettings original) : IDisposable
    {
        /// <summary>是否已还原。</summary>
        private int _restored;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _restored, 1) == 0)
            {
                guard.Restore(original);
                guard._logger.LogInformation("Pointer precision settings restored.");
            }
        }
    }
}
