namespace LumineDesk.Core.Configuration;

/// <summary>
/// 人手接管设置。
/// </summary>
public sealed class UserTakeoverSettings
{
    /// <summary>接管时的行为，默认暂停后恢复。</summary>
    public UserTakeoverMode Mode { get; set; } = UserTakeoverMode.PauseThenResume;

    /// <summary>最后一次人手操作之后空闲多少毫秒恢复，默认 750（原版推荐值）。</summary>
    public int PauseMs { get; set; } = 750;

    /// <summary>实际生效的暂停时长（秒），<see cref="UserTakeoverMode.Ignore"/> 时为 0。</summary>
    public double EffectivePauseSeconds => Mode == UserTakeoverMode.Ignore ? 0.0 : Math.Max(0, PauseMs) / 1000.0;
}
