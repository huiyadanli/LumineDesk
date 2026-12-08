namespace LumineDesk.Core.Configuration;

/// <summary>
/// 上次选择的游戏窗口特征，用于下次自动匹配。
/// </summary>
public sealed class WindowMatch
{
    /// <summary>进程名，如 YuanShen.exe。</summary>
    public string ProcessName { get; set; } = string.Empty;

    /// <summary>窗口类名。</summary>
    public string? ClassName { get; set; }
}
