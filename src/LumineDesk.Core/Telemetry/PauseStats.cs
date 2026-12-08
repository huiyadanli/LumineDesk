namespace LumineDesk.Core.Telemetry;

/// <summary>某类暂停（接管、失焦、退避等）的累计次数和时长，含正在进行的一次。</summary>
/// <param name="Count">次数。</param>
/// <param name="TotalSeconds">累计时长（秒）。</param>
public sealed record PauseStats(int Count, double TotalSeconds);
