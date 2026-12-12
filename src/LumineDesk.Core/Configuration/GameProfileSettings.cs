namespace LumineDesk.Core.Configuration;

/// <summary>
/// 单个游戏的配置（原版 <c>config.json</c> 的 <c>games.&lt;name&gt;</c>），未填写的项使用全局默认值。
/// </summary>
public sealed class GameProfileSettings
{
    /// <summary>任务指令，覆盖 <see cref="AppSettings.DefaultInstruction"/>。</summary>
    public string? Instruction { get; set; }

    /// <summary>游戏进程名（如 YuanShen.exe），用于自动匹配窗口。</summary>
    public string? ProcessName { get; set; }

    /// <summary>批次交接时松开的按键（协议按键名，如 "W"），覆盖全局默认值。</summary>
    public List<string>? HandoffReleaseKeys { get; set; }

    /// <summary>按键语义表（协议按键名 → continuous / pulse / …）。</summary>
    public Dictionary<string, string>? ActionProfile { get; set; }
}
