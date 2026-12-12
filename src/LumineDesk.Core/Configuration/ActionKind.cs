namespace LumineDesk.Core.Configuration;

/// <summary>
/// 按键的动作语义（原版 <c>ActionKind</c>），只有 <see cref="Continuous"/> 会影响自适应交接。
/// </summary>
public enum ActionKind
{
    /// <summary>持续动作（如移动），自适应模式下可以跨批次保持。</summary>
    Continuous,

    /// <summary>脉冲动作（如跳跃、交互）。</summary>
    Pulse,

    /// <summary>由模型决定时长的动作。</summary>
    ModelTimed,

    /// <summary>相对运动。</summary>
    RelativeMotion,

    /// <summary>未知语义。</summary>
    Unknown,
}
