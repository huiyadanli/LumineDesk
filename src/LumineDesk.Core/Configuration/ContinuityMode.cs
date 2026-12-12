namespace LumineDesk.Core.Configuration;

/// <summary>
/// 动作交接模式（原版 <c>action_continuity.mode</c>）。
/// </summary>
public enum ContinuityMode
{
    /// <summary>默认：批次边界按原版规则松开移动键，其他按键最多等待 100 ms 交接。</summary>
    Default,

    /// <summary>自适应：对配置为持续语义的按键，在推理延迟内按画面反馈有限延长。</summary>
    Adaptive,
}
