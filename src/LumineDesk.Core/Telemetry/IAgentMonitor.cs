using System.Text.Json.Nodes;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 运行过程的通知接收方（遥测汇总、界面）。所有回调都在热路径线程上同步调用，实现必须快速返回、不得阻塞。
/// </summary>
public interface IAgentMonitor
{
    /// <summary>会话开始：服务端配置已读取、system prompt 已拼好，即将控制游戏。默认不处理。</summary>
    void OnSessionStarted(SessionInfo info)
    {
    }

    /// <summary>状态变化。</summary>
    void OnStatus(AgentStatus status);

    /// <summary>一批动作开始执行。</summary>
    void OnActionStarted(int observationIndex, IReadOnlyList<ActionSlice> action);

    /// <summary>一条步骤记录已完成并提交到日志。记录对象此后不会再被修改。</summary>
    void OnRecord(JsonObject record);

    /// <summary>一个切片执行完毕（不含失焦等待的切片）。在动作线程上调用，默认不处理。</summary>
    /// <param name="actualSeconds">从开始执行到等待结束的实际时长。</param>
    /// <param name="targetSeconds">目标时长（33.3 ms）。</param>
    void OnSliceExecuted(double actualSeconds, double targetSeconds)
    {
    }
}

/// <summary>
/// 不做任何事的通知接收方。
/// </summary>
public sealed class NullAgentMonitor : IAgentMonitor
{
    /// <summary>单例。</summary>
    public static NullAgentMonitor Instance { get; } = new();

    /// <inheritdoc />
    public void OnStatus(AgentStatus status)
    {
    }

    /// <inheritdoc />
    public void OnActionStarted(int observationIndex, IReadOnlyList<ActionSlice> action)
    {
    }

    /// <inheritdoc />
    public void OnRecord(JsonObject record)
    {
    }
}
