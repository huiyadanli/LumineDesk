using System.ComponentModel;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace LumineDesk.App.Services;

/// <summary>
/// 设置、高级参数、提示词、诊断等辅助窗口的打开与关闭：窗口是单例，再次打开时激活已有窗口；
/// 普通关闭只隐藏，保留输入和滚动位置；主窗口退出时统一关闭。
/// </summary>
public sealed class WindowManager(IServiceProvider services)
{
    /// <summary>已经接管关闭行为的窗口。</summary>
    private readonly List<Window> _managed = [];

    /// <summary>是否正在随程序退出。</summary>
    private bool _isShuttingDown;

    /// <summary>显示指定类型的窗口并激活。</summary>
    /// <typeparam name="T">窗口类型（在组合根中注册为单例）。</typeparam>
    /// <param name="owner">所有者窗口；为 null 时使用主窗口。</param>
    public T Show<T>(Window? owner = null) where T : Window
    {
        var window = services.GetRequiredService<T>();
        if (!_managed.Contains(window))
        {
            _managed.Add(window);
            window.Closing += OnClosing;
        }

        owner ??= Application.Current?.MainWindow;
        if (window.Owner is null && owner is not null && !ReferenceEquals(owner, window) && owner.IsLoaded)
        {
            window.Owner = owner;
        }

        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
        return window;
    }

    /// <summary>程序退出时真正关闭全部辅助窗口。</summary>
    public void CloseAll()
    {
        _isShuttingDown = true;
        foreach (var window in _managed.ToArray())
        {
            window.Close();
        }

        _managed.Clear();
    }

    /// <summary>普通关闭只隐藏，不打断会话或未保存的编辑。</summary>
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_isShuttingDown || sender is not Window window)
        {
            return;
        }

        e.Cancel = true;
        window.Hide();
        window.Owner?.Activate();
    }
}
