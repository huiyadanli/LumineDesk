namespace LumineDesk.Core.Agent;

/// <summary>
/// 估计只出动作（不思考）时的推理延迟：平滑均值加上衰减的尾部（原版 <c>LatencyEstimate</c>）。
/// </summary>
public sealed class LatencyEstimate
{
    /// <summary>平滑均值（秒）。</summary>
    public double Mean { get; private set; }

    /// <summary>衰减尾部（秒）。</summary>
    public double Tail { get; private set; }

    /// <summary>
    /// 记录一次延迟。思考过的回合、非有限值和不在 (0, 60] 秒内的值被忽略。
    /// </summary>
    public void Observe(double seconds, bool reasoningEmitted = false)
    {
        if (reasoningEmitted || !double.IsFinite(seconds) || !(seconds > 0 && seconds <= 60))
        {
            return;
        }

        Mean = Mean != 0 ? Mean * 0.75 + seconds * 0.25 : seconds;
        Tail = Math.Max(seconds, Tail * 0.90);
    }

    /// <summary>预测值（秒）：均值与尾部的中点。</summary>
    public double Seconds => Mean + 0.5 * (Tail - Mean);
}
