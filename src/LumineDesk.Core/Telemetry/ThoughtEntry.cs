namespace LumineDesk.Core.Telemetry;

/// <summary>一条思考。</summary>
/// <param name="ObservationIndex">观察序号。</param>
/// <param name="Text">思考内容。</param>
/// <param name="ReceivedAtUnix">收到的时刻（Unix 秒）。</param>
public sealed record ThoughtEntry(int ObservationIndex, string Text, double ReceivedAtUnix);
