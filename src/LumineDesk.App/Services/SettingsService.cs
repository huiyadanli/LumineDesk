using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using LumineDesk.Core.Configuration;
using LumineDesk.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace LumineDesk.App.Services;

/// <summary>
/// 持有当前设置。界面线程修改 <see cref="Current"/> 后调用 <see cref="RequestSave"/>，500 ms 内没有新的修改才写盘（原子替换）。
/// 会话使用 <see cref="Snapshot"/> 得到的深拷贝，运行期间修改设置不影响正在运行的会话。
/// </summary>
public sealed class SettingsService
{
    /// <summary>防抖间隔。</summary>
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>设置存储。</summary>
    private readonly SettingsStore _store;

    /// <summary>日志。</summary>
    private readonly ILogger<SettingsService> _logger;

    /// <summary>防抖计时器（界面线程）。</summary>
    private readonly DispatcherTimer _timer;

    /// <summary>读取设置；首次启动生成本地 JSON；文件损坏时备份为 .broken 并使用默认值。</summary>
    public SettingsService(SettingsStore store, ILogger<SettingsService> logger, Composition.AppPaths paths)
    {
        _store = store;
        _logger = logger;
        try
        {
            Current = store.Load();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Cannot read {Path}; using defaults. The broken file is kept as .broken", paths.SettingsFile);
            TryBackup(paths.SettingsFile);
            Current = new AppSettings();
        }

        _timer = new DispatcherTimer { Interval = SaveDelay };
        _timer.Tick += (_, _) => Flush();

        // 首次启动就落盘，便于查看和编辑；已有配置只读取，避免启动时覆盖用户文件。
        if (!File.Exists(paths.SettingsFile))
        {
            Flush();
        }
    }

    /// <summary>当前设置，只在界面线程上读写。</summary>
    public AppSettings Current { get; }

    /// <summary>请求保存（防抖）。</summary>
    public void RequestSave()
    {
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>立即保存。失败只记录日志，不影响运行。</summary>
    public void Flush()
    {
        _timer.Stop();
        try
        {
            _store.Save(Current);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Cannot save settings: {Message}", exception.Message);
        }
    }

    /// <summary>当前设置的深拷贝，交给会话使用。</summary>
    public AppSettings Snapshot()
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(Current, SettingsStore.SerializerOptions);
        return JsonSerializer.Deserialize<AppSettings>(bytes, SettingsStore.SerializerOptions)!;
    }

    /// <summary>保留损坏的设置文件，便于用户找回。</summary>
    private static void TryBackup(string path)
    {
        try
        {
            File.Copy(path, path + ".broken", overwrite: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
