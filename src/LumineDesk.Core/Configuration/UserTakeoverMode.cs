namespace LumineDesk.Core.Configuration;

/// <summary>
/// 检测到人手操作鼠标时的行为。
/// </summary>
public enum UserTakeoverMode
{
    /// <summary>暂停模拟，最后一次人手操作之后空闲指定时长再恢复（原版 <c>--user-mouse-pause-ms</c>）。</summary>
    PauseThenResume,

    /// <summary>不检测，人手操作不影响模拟操作（原版默认值 0）。</summary>
    Ignore,
}
