using LumineDesk.Core.Configuration;

namespace LumineDesk.Core.Ports;

/// <summary>
/// 枚举可选的游戏窗口（Platform 实现）。
/// </summary>
public interface IWindowCatalog
{
    /// <summary>列出可见、有标题的顶层窗口（不含本程序的窗口）。</summary>
    IReadOnlyList<GameWindowInfo> List();

    /// <summary>按进程名（不区分大小写）和类名（有值时）查找窗口，用于自动选中上次的游戏。</summary>
    IReadOnlyList<GameWindowInfo> Find(WindowMatch match);

    /// <summary>读取单个窗口的信息，窗口不存在时返回 null。</summary>
    GameWindowInfo? Describe(nint handle);
}
