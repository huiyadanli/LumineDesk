using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using LumineDesk.App.Localization;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 运行记录页：每 250 ms 增量读取步骤历史，支持按状态筛选和按文本搜索。暂停和交接统计在 <see cref="PerformanceViewModel"/>。
/// </summary>
public sealed partial class DetailsViewModel : ObservableObject
{
    /// <summary>最多显示的行数。</summary>
    public const int MaxRows = 2000;

    /// <summary>遥测汇总。</summary>
    private readonly TelemetryHub _hub;

    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>已读到的序号。</summary>
    private long _sequence;

    /// <summary>已显示的会话代号。</summary>
    private long _generation = -1;

    /// <summary>筛选条件。</summary>
    [ObservableProperty]
    private Option<string> _filter;

    /// <summary>搜索文本（匹配思考、动作和错误）。</summary>
    [ObservableProperty]
    private string _search = string.Empty;

    /// <summary>选中的行。</summary>
    [ObservableProperty]
    private StepRowItem? _selected;

    /// <summary>是否已有记录（没有时页面显示空状态提示）。</summary>
    [ObservableProperty]
    private bool _hasRows;

    /// <summary>创建详情页。</summary>
    public DetailsViewModel(TelemetryHub hub, Translator translator)
    {
        _hub = hub;
        _translator = translator;
        Filters = new[] { "all", "executed", "error", "dropped", "reasoning" }
            .Select(value => new Option<string>(value, $"records.filter.{value}", translator))
            .ToArray();
        _filter = Filters[0];
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = Matches;
        Poll();
        new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Poll(),
            Dispatcher.CurrentDispatcher).Start();

        // 切换语言：从头重新读取，行内的状态和详情按新语言生成。
        translator.LanguageChanged += (_, _) =>
        {
            _generation = -1;
            Poll();
        };
    }

    /// <summary>全部行（最新的在最后）。</summary>
    public ObservableCollection<StepRowItem> Rows { get; } = [];

    /// <summary>筛选后的视图。</summary>
    public ICollectionView View { get; }

    /// <summary>筛选选项。</summary>
    public IReadOnlyList<Option<string>> Filters { get; }

    /// <summary>读取新增的步骤。</summary>
    internal void Poll()
    {
        var rows = _hub.ReadStepsAfter(_generation == -1 ? 0 : _sequence, out var latest, out var generation);
        if (generation != _generation)
        {
            // 新会话：清空后从头读取。
            _generation = generation;
            Rows.Clear();
            rows = _hub.ReadStepsAfter(0, out latest, out _);
        }

        _sequence = latest;
        foreach (var row in rows)
        {
            Rows.Add(new StepRowItem(row, _translator));
        }

        while (Rows.Count > MaxRows)
        {
            Rows.RemoveAt(0);
        }

        HasRows = Rows.Count > 0;
    }

    /// <summary>筛选变化时刷新视图。</summary>
    partial void OnFilterChanged(Option<string> value) => View.Refresh();

    /// <summary>搜索变化时刷新视图。</summary>
    partial void OnSearchChanged(string value) => View.Refresh();

    /// <summary>一行是否满足筛选和搜索。</summary>
    private bool Matches(object item)
    {
        var row = ((StepRowItem)item).Row;
        var byStatus = Filter.Value switch
        {
            "executed" => row.Status == "executed",
            "error" => ((StepRowItem)item).IsError,
            "dropped" => row.Status is "discarded" or "cancelled",
            "reasoning" => row.Reasoning,
            _ => true,
        };
        if (!byStatus || Search.Length == 0)
        {
            return byStatus;
        }

        return row.Thought.Contains(Search, StringComparison.OrdinalIgnoreCase)
               || row.Action.Contains(Search, StringComparison.OrdinalIgnoreCase)
               || (row.Error?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false);
    }
}
