namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 运行状态，用于遮罩和界面展示。
/// </summary>
public enum AgentState
{
    /// <summary>准备中：检查服务、重置上下文、等待首帧。</summary>
    Starting,

    /// <summary>正常运行。</summary>
    Running,

    /// <summary>人手接管，暂停中。</summary>
    UserTakeover,

    /// <summary>正在把游戏切到前台。</summary>
    Refocusing,

    /// <summary>游戏失焦，等待切回。</summary>
    FocusLost,

    /// <summary>推理失败，退避等待重试。</summary>
    RetryBackoff,

    /// <summary>连续无效动作，正在重置模型上下文。</summary>
    ContextReset,

    /// <summary>已停止。</summary>
    Stopped,

    /// <summary>因错误结束。</summary>
    Failed,
}
