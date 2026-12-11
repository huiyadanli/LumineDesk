using LumineDesk.App.Localization;
using LumineDesk.Core.Protocol;
using LumineDesk.Core.Telemetry;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 主窗口运行面板、遮罩和统计页共用的快照文本与色调。
/// </summary>
public static class SnapshotText
{
    /// <summary>连续无效动作达到多少次时在横幅中提醒（服务端上下文在 5 次时重置）。</summary>
    public const int InvalidActionWarning = 2;

    /// <summary>连续无效动作达到多少次时重置上下文（与原版相同）。</summary>
    public const int InvalidActionLimit = 5;

    /// <summary>毫秒值，没有值时为 “—”。</summary>
    public static string Ms(double? value) => value switch
    {
        null => "—",
        < 10 and > -10 => value.Value.ToString("F2"),
        < 100 and > -100 => value.Value.ToString("F1"),
        _ => value.Value.ToString("F0"),
    };

    /// <summary>整数毫秒，用于大号数字；没有值时为 “—”。</summary>
    public static string WholeMs(double? value) => value is { } ms ? Math.Round(ms).ToString("F0") : "—";

    /// <summary>时长 m:ss 或 h:mm:ss。</summary>
    public static string Duration(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return span.TotalHours >= 1 ? span.ToString(@"h\:mm\:ss") : span.ToString(@"m\:ss");
    }

    /// <summary>token 数的简写：32768 → 32K，128000 → 128K，不足 1000 原样显示。</summary>
    public static string Tokens(int tokens)
    {
        if (tokens < 1000)
        {
            return tokens.ToString();
        }

        var thousands = tokens % 1024 == 0 ? tokens / 1024.0 : tokens / 1000.0;
        return thousands.ToString(thousands >= 100 ? "F0" : "0.#") + "K";
    }

    /// <summary>运行状态的色调：运行为正常，暂停类为注意，出错为严重，其他为中性。</summary>
    public static StatusTone Tone(AgentState state) => state switch
    {
        AgentState.Running => StatusTone.Good,
        AgentState.UserTakeover or AgentState.FocusLost or AgentState.Refocusing or AgentState.RetryBackoff
            or AgentState.ContextReset => StatusTone.Warning,
        AgentState.Failed => StatusTone.Critical,
        _ => StatusTone.Neutral,
    };

    /// <summary>延迟按 200 ms 预算着色：不超过预算为正常，不超过两倍为注意，其余为严重；没有数据为中性。</summary>
    public static StatusTone LatencyTone(double? milliseconds) => milliseconds switch
    {
        null => StatusTone.Neutral,
        <= TelemetryHub.BatchBudgetMs => StatusTone.Good,
        <= TelemetryHub.BatchBudgetMs * 2 => StatusTone.Warning,
        _ => StatusTone.Critical,
    };

    /// <summary>
    /// 非正常运行时的完整说明（主窗口横幅、遮罩横幅）：接管、失焦倒计时、重试退避、上下文重置、连续无效动作。
    /// 正常运行且没有异常时为 null。
    /// </summary>
    /// <param name="translator">翻译。</param>
    /// <param name="snapshot">快照。</param>
    /// <param name="monotonicNow">当前单调时间（与 <see cref="AgentStatus.Deadline"/> 同一时钟）。</param>
    public static string? Banner(Translator translator, TelemetrySnapshot snapshot, double monotonicNow)
    {
        var status = snapshot.Status;
        var remaining = status.Deadline is { } deadline ? Math.Max(0, Math.Ceiling(deadline - monotonicNow)) : (double?)null;
        return status.State switch
        {
            AgentState.UserTakeover => translator.Get("banner.takeover"),
            AgentState.Refocusing => translator.Get("banner.refocusing"),
            AgentState.FocusLost => remaining is { } seconds
                ? translator.Format("banner.focusLost", seconds)
                : translator.Get("banner.focusLostNoDeadline"),
            AgentState.RetryBackoff => translator.Format("banner.retry", remaining ?? 0,
                snapshot.Pauses.GetValueOrDefault(AgentState.RetryBackoff)?.Count ?? 1),
            AgentState.ContextReset => translator.Get("banner.contextReset"),
            AgentState.Running when snapshot.ConsecutiveInvalidActions >= InvalidActionWarning =>
                translator.Format("banner.invalid", snapshot.ConsecutiveInvalidActions, InvalidActionLimit),
            _ => null,
        };
    }

    /// <summary>失焦等待还剩几秒（向上取整），不在失焦等待时为 null。</summary>
    public static int? FocusCountdown(TelemetrySnapshot snapshot, double monotonicNow) =>
        snapshot.Status is { State: AgentState.FocusLost, Deadline: { } deadline }
            ? (int)Math.Max(0, Math.Ceiling(deadline - monotonicNow))
            : null;

    /// <summary>“n 秒前 / n 分钟前”。</summary>
    public static string Ago(Translator translator, double seconds) => seconds < 60
        ? translator.Format("time.secondsAgo", Math.Max(0, Math.Floor(seconds)))
        : translator.Format("time.minutesAgo", Math.Floor(seconds / 60));

    /// <summary>按键在遮罩切片格中的简写：字母和数字大写，Shift 用 ⇧，鼠标键用本地化名称。</summary>
    public static string KeyLabel(Translator translator, string key) => key switch
    {
        "shift" or "shiftright" => "⇧",
        "ctrl" or "ctrlright" => "Ctrl",
        "alt" or "altright" => "Alt",
        "space" => "Space",
        "up" => "↑",
        "down" => "↓",
        "left" => "←",
        "right" => "→",
        "capslock" => "Caps",
        "esc" => "Esc",
        KeyNames.LeftMouse or KeyNames.RightMouse or KeyNames.MiddleMouse => translator.Get("key." + key),
        { Length: 1 } => key.ToUpperInvariant(),
        ['f', _, ..] when key[1..].All(char.IsAsciiDigit) => key.ToUpperInvariant(),
        _ => char.ToUpperInvariant(key[0]) + key[1..],
    };

    /// <summary>鼠标位移的方向箭头（8 个方向），没有位移时为 null。</summary>
    public static string? Arrow(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
        {
            return null;
        }

        // 屏幕坐标 dy 向下为正，换成数学角度后按 45° 分区。
        var angle = Math.Atan2(-dy, dx) * 180 / Math.PI;
        var sector = (int)Math.Round((angle + 360) % 360 / 45) % 8;
        return sector switch
        {
            0 => "→",
            1 => "↗",
            2 => "↑",
            3 => "↖",
            4 => "←",
            5 => "↙",
            6 => "↓",
            _ => "↘",
        };
    }
}
