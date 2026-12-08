using System.Text.Json.Nodes;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Telemetry;

/// <summary>
/// 把通知按顺序转给多个接收方。
/// </summary>
/// <param name="monitors">接收方。</param>
public sealed class CompositeAgentMonitor(params IAgentMonitor[] monitors) : IAgentMonitor
{
    /// <inheritdoc />
    public void OnSessionStarted(SessionInfo info)
    {
        foreach (var monitor in monitors)
        {
            monitor.OnSessionStarted(info);
        }
    }

    /// <inheritdoc />
    public void OnStatus(AgentStatus status)
    {
        foreach (var monitor in monitors)
        {
            monitor.OnStatus(status);
        }
    }

    /// <inheritdoc />
    public void OnActionStarted(int observationIndex, IReadOnlyList<ActionSlice> action)
    {
        foreach (var monitor in monitors)
        {
            monitor.OnActionStarted(observationIndex, action);
        }
    }

    /// <inheritdoc />
    public void OnRecord(JsonObject record)
    {
        foreach (var monitor in monitors)
        {
            monitor.OnRecord(record);
        }
    }

    /// <inheritdoc />
    public void OnSliceExecuted(double actualSeconds, double targetSeconds)
    {
        foreach (var monitor in monitors)
        {
            monitor.OnSliceExecuted(actualSeconds, targetSeconds);
        }
    }
}
