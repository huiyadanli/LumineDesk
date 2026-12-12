using System.Text.Json.Nodes;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;
using LumineDesk.Core.Telemetry;
using LumineDesk.Core.Tests.Fakes;

namespace LumineDesk.Core.Tests.Telemetry;

/// <summary>遥测汇总、分位数和动作文本。</summary>
public class TelemetryTests
{
    /// <summary>分位数与 numpy.percentile（linear）一致。</summary>
    [Fact]
    public void PercentileMatchesNumpyLinear()
    {
        double[] sorted = [1, 2, 3, 4, 10];
        Assert.Equal(3.0, MetricWindow.Percentile(sorted, 0.5), 9);
        Assert.Equal(8.8, MetricWindow.Percentile(sorted, 0.95), 9);
        Assert.Equal(1.0, MetricWindow.Percentile([1.0], 0.95), 9);
    }

    /// <summary>窗口满后丢弃最旧的样本，非有限值忽略。</summary>
    [Fact]
    public void WindowKeepsLatestSamples()
    {
        var window = new MetricWindow(3);
        Assert.Null(window.Summarize());
        foreach (var value in new[] { 100.0, 1, 2, double.NaN, 3 })
        {
            window.Add(value);
        }

        var summary = window.Summarize()!;
        Assert.Equal(3, summary.Count);
        Assert.Equal(3, summary.Last);
        Assert.Equal(3, summary.Max);
        Assert.Equal(2, summary.P50);
    }

    /// <summary>从一条完整记录中取出全链路耗时、上下文占用和思考。</summary>
    [Fact]
    public void RecordFeedsMetricsContextAndThoughts()
    {
        var clock = new ManualClock();
        var hub = new TelemetryHub(clock);
        hub.OnSessionStarted(new SessionInfo("genshin_impact_cn", "go", ModelMode.Reasoning, "http://x", 32768, 60, 4, 10, "log"));
        hub.OnRecord(new JsonObject
        {
            ["observation_index"] = 7,
            ["observation_age_ms"] = 12.5,
            ["capture_before_publish_ms"] = 6.5,
            ["capture_gpu_copy_submit_ms"] = 0.2,
            ["capture_map_wait_ms"] = 4.0,
            ["capture_cpu_copy_ms"] = 0.4,
            ["observation_source_age_ms"] = 25.0,
            ["observation_captured_at_unix"] = 100.000,
            ["frame_resize_ms"] = 1.5,
            ["frame_encode_ms"] = 3.0,
            ["inference_status"] = "completed",
            ["inference_latency_ms"] = 250.0,
            ["response_received_at_unix"] = 100.300,
            ["action_started_at_unix"] = 100.350,
            ["action_status"] = "executed",
            ["action_slices_duration_ms"] = 200.4,
            ["action_overrun_ms"] = 0.4,
            ["thought"] = "向前走",
            ["reasoning_emitted"] = true,
            ["transport_timing"] = new JsonObject
            {
                ["request_json_encode_ms"] = 0.8,
                ["response_json_decode_ms"] = 0.2,
                ["server_timing"] = new JsonObject { ["server_total_ms"] = 230.0 },
            },
            ["server_usage"] = new JsonObject
            {
                ["usage"] = new JsonObject { ["prompt_tokens"] = 8192, ["completion_tokens"] = 40 },
                ["finish_reason"] = "stop",
                ["_latency_ms"] = 220.0,
                ["_gpu_wall_ms"] = 200.0,
            },
            ["reasoning_context"] = new JsonObject
            {
                ["reasoning_history_rounds"] = 4,
                ["action_frames_before_current"] = 30,
                ["action_window_frames"] = 60,
            },
            ["reasoning_history"] = new JsonArray(new JsonObject(), new JsonObject()),
            ["action_continuity"] = new JsonObject { ["reason"] = "successor" },
        });

        var snapshot = hub.Snapshot();
        Assert.Equal(1, snapshot.Counters.Executed);
        Assert.Equal(1, snapshot.Counters.ReasoningRounds);
        Assert.Equal(20.0, snapshot.Metrics[TelemetryMetric.Network].Last, 6);
        Assert.Equal(50.0, snapshot.Metrics[TelemetryMetric.QueueWait].Last, 3);
        Assert.Equal(350.0, snapshot.Metrics[TelemetryMetric.EndToEnd].Last, 3);
        Assert.Equal(220.0, snapshot.Metrics[TelemetryMetric.ModelLatency].Last);
        Assert.Equal(6.5, snapshot.Metrics[TelemetryMetric.CaptureBeforePublish].Last);
        Assert.Equal(0.2, snapshot.Metrics[TelemetryMetric.CaptureGpuCopySubmit].Last);
        Assert.Equal(4.0, snapshot.Metrics[TelemetryMetric.CaptureMapWait].Last);
        Assert.Equal(0.4, snapshot.Metrics[TelemetryMetric.CaptureCpuCopy].Last);
        Assert.Equal(25.0, snapshot.Metrics[TelemetryMetric.ObservationSourceAge].Last);
        Assert.Equal(12.5, snapshot.Metrics[TelemetryMetric.ObservationAge].Last);
        Assert.Equal(0.25, snapshot.Context.Fill!.Value, 6);
        Assert.Equal(2, snapshot.Context.HistoryRounds);
        Assert.Equal(30, snapshot.Context.ActionFrames);
        Assert.Equal("向前走", Assert.Single(snapshot.Thoughts).Text);
        Assert.Equal(1, snapshot.ContinuityReasons["successor"]);
    }

    /// <summary>出错的推理不计入推理耗时，错误进入快照；会话重新开始时清空。</summary>
    [Fact]
    public void ErrorsAreCountedAndSessionResets()
    {
        var hub = new TelemetryHub(new ManualClock());
        hub.OnRecord(new JsonObject
        {
            ["inference_status"] = "error",
            ["inference_latency_ms"] = 5000.0,
            ["action_status"] = "inference_error",
            ["error"] = "timeout",
        });

        var snapshot = hub.Snapshot();
        Assert.Equal(1, snapshot.Counters.InferenceErrors);
        Assert.False(snapshot.Metrics.ContainsKey(TelemetryMetric.Inference));
        Assert.Equal("timeout", snapshot.LastError);

        hub.OnSessionStarted(new SessionInfo("g", "i", ModelMode.Instant, "u", null, null, null, 0, null));
        snapshot = hub.Snapshot();
        Assert.Equal(0, snapshot.Counters.Steps);
        Assert.Null(snapshot.LastError);
        Assert.Null(snapshot.Context.Fill);
    }

    /// <summary>状态变化时更新进入时刻，版本号递增。</summary>
    [Fact]
    public void StatusTracksSinceAndVersion()
    {
        var clock = new ManualClock();
        var hub = new TelemetryHub(clock);
        var version = hub.Snapshot().Version;
        clock.Advance(5);
        hub.OnStatus(new AgentStatus(AgentState.Running));
        clock.Advance(1);
        hub.OnStatus(new AgentStatus(AgentState.Running, "again"));
        var snapshot = hub.Snapshot();
        Assert.Equal(clock.UnixNow - 1, snapshot.StatusSinceUnix, 6);
        Assert.Equal(version + 2, snapshot.Version);
        hub.OnActionStarted(3, [new ActionSlice(0, 0, 0, ["w"])]);
        Assert.Equal(3, hub.Snapshot().CurrentActionIndex);
        hub.OnStatus(new AgentStatus(AgentState.Stopped));
        Assert.Null(hub.Snapshot().CurrentAction);
    }

    /// <summary>最近样本按时间顺序返回；超阈值比例。</summary>
    [Fact]
    public void WindowRecentAndFractionAbove()
    {
        var window = new MetricWindow(4);
        Assert.Null(window.FractionAbove(1));
        foreach (var value in new double[] { 1, 2, 3, 4, 5, 6 })
        {
            window.Add(value);
        }

        Assert.Equal([5.0, 6.0], window.Recent(2));
        Assert.Equal([3.0, 4.0, 5.0, 6.0], window.Recent(10));
        Assert.Equal(0.5, window.FractionAbove(4.5));
    }

    /// <summary>暂停次数和时长（含进行中的一次）、切片偏差、距上次思考的步数和步骤历史。</summary>
    [Fact]
    public void PausesSlicesThoughtsAndHistory()
    {
        var clock = new ManualClock();
        var hub = new TelemetryHub(clock);
        hub.OnSessionStarted(new SessionInfo("g", "i", ModelMode.Reasoning, "u", null, null, 4, 10, null));
        var generation = hub.Snapshot().StepGeneration;
        hub.OnStatus(new AgentStatus(AgentState.Running));
        hub.OnStatus(new AgentStatus(AgentState.UserTakeover));
        clock.Advance(2);
        hub.OnStatus(new AgentStatus(AgentState.Running));
        hub.OnStatus(new AgentStatus(AgentState.UserTakeover));
        clock.Advance(0.5);
        var pause = hub.Snapshot().Pauses[AgentState.UserTakeover];
        Assert.Equal(2, pause.Count);
        Assert.Equal(2.5, pause.TotalSeconds, 6);
        hub.OnStatus(new AgentStatus(AgentState.Running));

        hub.OnSliceExecuted(0.0345, 1 / 30.0);
        Assert.Equal(1.1667, hub.Snapshot().Metrics[TelemetryMetric.SliceDeviation].Last, 3);

        JsonObject Record(int index, bool reasoning) => new()
        {
            ["observation_index"] = index,
            ["inference_status"] = "completed",
            ["action_status"] = "executed",
            ["reasoning_emitted"] = reasoning,
            ["thought"] = reasoning ? "t" : string.Empty,
            ["action_string"] = ActionSlice.ToJson([new ActionSlice(5, 0, 0, ["w"]), new ActionSlice(0, 0, 0, ["w"])]),
            ["action_continuity"] = new JsonObject
            {
                ["reason"] = "successor",
                ["extension"] = new JsonObject { ["duration_ms"] = 42.0 },
            },
        };

        hub.OnRecord(Record(0, false));
        hub.OnRecord(Record(1, true));
        hub.OnRecord(Record(2, false));
        hub.OnRecord(Record(3, false));
        var snapshot = hub.Snapshot();
        Assert.Equal(2, snapshot.StepsSinceThought);
        Assert.Contains("42", snapshot.LastContinuity);

        var rows = hub.ReadStepsAfter(0, out var latest, out var rowGeneration);
        Assert.Equal(4, rows.Count);
        Assert.Equal(4, latest);
        Assert.Equal(generation, rowGeneration);
        Assert.Equal("W ×2 · mouse (5, 0)", rows[0].Action);
        Assert.True(rows[1].Reasoning);
        Assert.Empty(hub.ReadStepsAfter(latest, out _, out _));

        hub.OnSessionStarted(new SessionInfo("g", "i", ModelMode.Instant, "u", null, null, null, 0, null));
        Assert.Empty(hub.ReadStepsAfter(0, out _, out var next));
        Assert.NotEqual(generation, next);
    }

    /// <summary>状态变化生成事件；同一状态重复通知不拆分；会话结束时写出未结束的事件。</summary>
    [Fact]
    public void RunEventRecorderWritesTransitions()
    {
        var clock = new ManualClock();
        var log = new MemoryRunLog();
        var recorder = new RunEventRecorder(log, clock);
        recorder.OnStatus(new AgentStatus(AgentState.Running));
        recorder.OnStatus(new AgentStatus(AgentState.Refocusing, "Focusing"));
        clock.Advance(2);
        recorder.OnStatus(new AgentStatus(AgentState.FocusLost, "Switch"));
        clock.Advance(1);
        recorder.OnStatus(new AgentStatus(AgentState.FocusLost, "again"));
        clock.Advance(1);
        recorder.OnStatus(new AgentStatus(AgentState.Running));
        recorder.OnStatus(new AgentStatus(AgentState.RetryBackoff, "timeout"));
        clock.Advance(0.25);
        recorder.Complete("failed", "boom");
        recorder.Complete("failed", "boom");

        Assert.Equal(["refocus", "focus_lost", "retry_backoff"], log.Events.Select(e => e["event"]!.GetValue<string>()));
        Assert.Equal("focus_lost", log.Events[0]["ended_by"]!.GetValue<string>());
        Assert.Equal(2000, log.Events[0]["duration_ms"]!.GetValue<double>(), 6);
        Assert.Equal(2000, log.Events[1]["duration_ms"]!.GetValue<double>(), 6);
        Assert.Equal("Switch", log.Events[1]["message"]!.GetValue<string>());
        Assert.Equal("running", log.Events[1]["ended_by"]!.GetValue<string>());
        Assert.Equal("failed", log.Events[2]["ended_by"]!.GetValue<string>());
        Assert.Equal("boom", log.Events[2]["error"]!.GetValue<string>());
    }

    /// <summary>从 action_string 还原切片；格式不对时返回 null。</summary>
    [Fact]
    public void ActionFormatterParsesRecordJson()
    {
        var json = ActionSlice.ToJson([new ActionSlice(1, -2, 3, ["w", "LMB"])]);
        var slice = Assert.Single(ActionFormatter.FromJson(json)!);
        Assert.Equal(new[] { "w", "LMB" }, slice.Keys);
        Assert.Equal((1, -2, 3), (slice.Dx, slice.Dy, slice.Wheel));
        Assert.Null(ActionFormatter.FromJson(JsonValue.Create("raw text")));
        Assert.Null(ActionFormatter.FromJson(new JsonArray(new JsonArray(1, 2))));
    }

    /// <summary>动作文本合并相邻相同的按键组合，汇总鼠标。</summary>
    [Fact]
    public void ActionFormatterMergesRuns()
    {
        IReadOnlyList<ActionSlice> action =
        [
            new(10, 0, 0, ["w", "shift"]),
            new(10, -5, 0, ["w", "shift"]),
            new(0, 0, 0, []),
            new(0, 0, 1, ["LMB"]),
        ];
        Assert.Equal("W Shift ×2 → — → LMB · mouse (20, -5) · wheel 1", ActionFormatter.Format(action));
        Assert.Equal("(none)", ActionFormatter.Format([]));
    }
}
