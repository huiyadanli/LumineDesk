namespace LumineDesk.Core.Agent;

/// <summary>
/// continuity 判断用的画面快照（原版 <c>Observation</c>），不含像素。
/// </summary>
/// <param name="FrameId">帧序号。</param>
/// <param name="CapturedAt">采集时刻（单调时间）。</param>
/// <param name="Signature">20x12 缩略图的灰度签名；未开启画面反馈时为空。</param>
/// <param name="Height">画面高度。</param>
/// <param name="Width">画面宽度。</param>
public sealed record ContinuityObservation(long FrameId, double CapturedAt, int[] Signature, int Height, int Width)
{
    /// <summary>画面尺寸是否相同（原版比较 <c>geometry</c>）。</summary>
    public bool SameGeometry(ContinuityObservation other) => Height == other.Height && Width == other.Width;
}
