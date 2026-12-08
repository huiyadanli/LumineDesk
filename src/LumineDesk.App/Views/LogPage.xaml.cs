using System.Collections.Specialized;
using System.Windows.Threading;
using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>日志页：程序日志列表；开启自动滚动时，有新日志就滚动到底部。</summary>
public partial class LogPage
{
    /// <summary>日志页 ViewModel。</summary>
    private readonly LogViewModel _viewModel;

    /// <summary>是否已排队一次滚动到底部（同一轮新增多行时只滚动一次）。</summary>
    private bool _scrollPending;

    /// <summary>创建日志页。</summary>
    /// <param name="viewModel">日志页 ViewModel。</param>
    public LogPage(LogViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        viewModel.Lines.CollectionChanged += OnLinesChanged;
    }

    /// <summary>
    /// 有新日志时排队滚动到最后一行。不能在 CollectionChanged 里同步滚动：此时 ListBox 可能还没收到同一个事件，
    /// ScrollIntoView 触发的布局会发现项数不一致并抛异常；异常写入日志后又新增一行，形成循环。
    /// </summary>
    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || _scrollPending || !_viewModel.AutoScroll)
        {
            return;
        }

        _scrollPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, ScrollToEnd);
    }

    /// <summary>滚动到最后一行（在本轮集合变化都处理完之后执行）。</summary>
    private void ScrollToEnd()
    {
        _scrollPending = false;
        if (LogList.Items.Count > 0)
        {
            LogList.ScrollIntoView(LogList.Items[^1]);
        }
    }
}
