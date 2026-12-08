using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LumineDesk.App.Composition;
using LumineDesk.App.Logging;
using LumineDesk.App.Services;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 日志页：每 250 ms 从 <see cref="UiLogBuffer"/> 增量读取程序日志，可只看警告和错误，可打开日志所在的文件夹。
/// </summary>
public sealed partial class LogViewModel : ObservableObject
{
    /// <summary>界面最多保留的日志行数。</summary>
    public const int MaxLines = 1000;

    /// <summary>日志缓冲。</summary>
    private readonly UiLogBuffer _buffer;

    /// <summary>程序路径。</summary>
    private readonly AppPaths _paths;

    /// <summary>设置（读取执行日志目录）。</summary>
    private readonly SettingsService _settings;

    /// <summary>打开文件夹。</summary>
    private readonly FolderLauncher _launcher;

    /// <summary>已读到的序号。</summary>
    private long _sequence;

    /// <summary>是否只显示警告和错误。</summary>
    [ObservableProperty]
    private bool _warningsOnly;

    /// <summary>有新日志时是否自动滚动到底部。</summary>
    [ObservableProperty]
    private bool _autoScroll = true;

    /// <summary>创建日志页。</summary>
    public LogViewModel(UiLogBuffer buffer, AppPaths paths, SettingsService settings, FolderLauncher launcher)
    {
        _buffer = buffer;
        _paths = paths;
        _settings = settings;
        _launcher = launcher;
        View = CollectionViewSource.GetDefaultView(Lines);
        View.Filter = item => !WarningsOnly || ((LogLine)item).IsWarning;
        Poll();
        new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Poll(),
            Dispatcher.CurrentDispatcher).Start();
    }

    /// <summary>全部日志行（最新的在最后）。</summary>
    public ObservableCollection<LogLine> Lines { get; } = [];

    /// <summary>筛选后的视图。</summary>
    public ICollectionView View { get; }

    /// <summary>读取新增的日志行。</summary>
    internal void Poll()
    {
        foreach (var line in _buffer.ReadAfter(_sequence, out _sequence))
        {
            Lines.Add(line);
        }

        while (Lines.Count > MaxLines)
        {
            Lines.RemoveAt(0);
        }
    }

    /// <summary>清空界面上的日志（不影响日志文件）。</summary>
    [RelayCommand]
    private void Clear() => Lines.Clear();

    /// <summary>打开程序日志文件夹。</summary>
    [RelayCommand]
    private void OpenLogFolder() => _launcher.Open(_paths.LogDirectory);

    /// <summary>打开执行日志（JSONL）文件夹。</summary>
    [RelayCommand]
    private void OpenExecutionFolder() => _launcher.Open(_paths.Resolve(_settings.Current.ExecutionDataDirectory));

    /// <summary>切换筛选时刷新视图。</summary>
    partial void OnWarningsOnlyChanged(bool value) => View.Refresh();
}
