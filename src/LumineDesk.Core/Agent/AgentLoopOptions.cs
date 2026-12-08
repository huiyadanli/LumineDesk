using LumineDesk.Core.Configuration;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 运行循环的参数。
/// </summary>
public sealed record AgentLoopOptions
{
    /// <summary>连续多少次无效动作后重置模型上下文（原版 <c>INVALID_ACTION_RESET_THRESHOLD</c>）。</summary>
    public const int InvalidActionResetThreshold = 5;

    /// <summary>下一批推理未返回时，非移动键最多保持的交接宽限（秒，原版 <c>INPUT_HANDOFF_GRACE_SECONDS</c>）。</summary>
    public const double InputHandoffGraceSeconds = 0.100;

    /// <summary>任务指令。</summary>
    public required string Instruction { get; init; }

    /// <summary>完整的 system prompt。</summary>
    public required string SystemPrompt { get; init; }

    /// <summary>最大请求步数，0 表示不限。</summary>
    public int MaxSteps { get; init; }

    /// <summary>批次交接时松开的规范按键名（移动键）。</summary>
    public required IReadOnlySet<string> HandoffReleaseKeys { get; init; }

    /// <summary>动作交接设置。</summary>
    public ContinuitySettings Continuity { get; init; } = new();

    /// <summary>按键语义表。</summary>
    public IReadOnlyDictionary<string, ActionKind> ActionProfile { get; init; } = new Dictionary<string, ActionKind>();
}
