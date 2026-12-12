using System.Text.Json.Nodes;
using LumineDesk.Core.Agent;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Protocol;
using LumineDesk.Core.Tests.Fakes;

namespace LumineDesk.Core.Tests.Agent;

/// <summary>自适应交接。</summary>
public class ActionContinuityTests
{
    /// <summary>W 为持续语义，Space 为脉冲。</summary>
    private static readonly Dictionary<string, ActionKind> Profile = new()
    {
        ["w"] = ActionKind.Continuous,
        ["shift"] = ActionKind.Continuous,
        ["space"] = ActionKind.Pulse,
    };

    /// <summary>创建交接器。</summary>
    private static ActionContinuity Create(bool visualFeedback = true, ManualClock? clock = null) =>
        new(new ContinuitySettings { Mode = ContinuityMode.Adaptive, VisualFeedback = visualFeedback }, Profile,
            clock ?? new ManualClock());

    /// <summary>构造一批切片，最后两片按指定按键。</summary>
    private static IReadOnlyList<ActionSlice> Batch(string[] tailKeys, int tailDx = 0) =>
    [
        new(5, 0, 0, ["w", "space"]), ActionSlice.Empty, ActionSlice.Empty, ActionSlice.Empty,
        new(tailDx, 0, 0, tailKeys), new(0, 0, 0, tailKeys),
    ];

    /// <summary>只有最后两片都只按持续键、无鼠标动作时，才保留与当前按住键的交集。</summary>
    [Fact]
    public void Eligible_RequiresContinuousTailWithoutMouse()
    {
        var continuity = Create();
        var active = new HashSet<string> { "w", "shift" };
        Assert.Equal(new HashSet<string> { "w", "shift" }, continuity.Eligible(Batch(["w", "shift"]), active));
        Assert.Equal(new HashSet<string> { "w" }, continuity.Eligible(Batch(["w"]), active));
        Assert.Empty(continuity.Eligible(Batch(["w", "space"]), active));
        Assert.Empty(continuity.Eligible(Batch(["w"], tailDx: 3), active));
        Assert.Empty(continuity.Eligible(Batch(["w"]), new HashSet<string>()));
        Assert.Empty(continuity.Eligible([new ActionSlice(0, 0, 0, ["w"])], active));
    }

    /// <summary>截止时刻取“批次结束 + 最大延长”与“请求时刻 + 预测延迟”的较早者。</summary>
    [Fact]
    public void BudgetEnd_TakesEarlierDeadline()
    {
        var continuity = Create();
        Assert.Equal(10.18, continuity.BudgetEnd(10, 9.9, 1), 9);
        Assert.Equal(10.0, continuity.BudgetEnd(10, 9.9, 0.1), 9);
    }

    /// <summary>陈旧、尺寸变化、缺少签名、场景突变和画面停滞分别给出原因。</summary>
    [Fact]
    public void InvalidObservation_ReportsReasons()
    {
        var continuity = Create();
        ContinuityObservation Obs(long id, double at, int value, int width = 1920) =>
            new(id, at, Enumerable.Repeat(value, 240).ToArray(), 1080, width);

        Assert.Equal("stale_observation", continuity.InvalidObservation(10, null, null));
        Assert.Equal("stale_observation", continuity.InvalidObservation(10, null, Obs(1, 9.7, 0)));
        Assert.Equal("stale_observation", continuity.InvalidObservation(10, null, Obs(1, 10.1, 0)));
        Assert.Equal("scene_change", continuity.InvalidObservation(10, Obs(1, 9.9, 0, 1280), Obs(2, 9.95, 0)));
        Assert.Equal("missing_visual_feedback", continuity.InvalidObservation(10, null, Obs(1, 9.9, 0)));
        Assert.Equal("scene_change", continuity.InvalidObservation(10, Obs(1, 9.9, 0), Obs(2, 9.95, 60)));
        Assert.Equal("no_visual_progress", continuity.InvalidObservation(10, Obs(1, 9.9, 10), Obs(2, 9.95, 11), requireMotion: true));
        Assert.Equal("no_visual_progress", continuity.InvalidObservation(10, Obs(2, 9.9, 10), Obs(2, 9.95, 20), requireMotion: true));
        Assert.Null(continuity.InvalidObservation(10, Obs(1, 9.9, 10), Obs(2, 9.95, 20), requireMotion: true));
        Assert.Null(Create(visualFeedback: false).InvalidObservation(10, null, Obs(1, 9.9, 0)));
    }

    /// <summary>没有持续意图时松开全部按键。</summary>
    [Fact]
    public void Handoff_ReleasesEverythingWithoutContinuousIntent()
    {
        using var env = new TestEnvironment();
        env.Game.Step([new ActionSlice(0, 0, 0, ["space", "w"])], keepInputs: () => true);
        Assert.Equal(new HashSet<string> { "space", "w" }, env.Game.ActiveKeys);

        var record = new JsonObject();
        var kept = Create(clock: null).Handoff(env.Game, Batch(["space"]), null, 0, 0, env.Game.ContinuityFocus(), null, record);
        Assert.False(kept);
        Assert.Empty(env.Game.ActiveKeys);
        Assert.Equal("no_continuous_intent", record["reason"]!.GetValue<string>());
    }

    /// <summary>下一批已返回且第一片仍按同一持续键时保留，否则松开。</summary>
    [Fact]
    public async Task Handoff_KeepsKeysContinuedBySuccessor()
    {
        using var env = new TestEnvironment();
        var continuity = new ActionContinuity(
            new ContinuitySettings { Mode = ContinuityMode.Adaptive, VisualFeedback = false }, Profile, env.Clock);
        env.Game.Step(Batch(["w"]), keepInputs: () => true);
        Assert.Contains("w", env.Game.ActiveKeys);

        var successor = new PendingInference(1, () => Task.FromResult(new InferenceResult(string.Empty,
            [new ActionSlice(0, 0, 0, ["w"]), ActionSlice.Empty], new JsonObject { ["reasoning_emitted"] = false })));
        await successor.Task;
        var record = new JsonObject();
        var kept = continuity.Handoff(env.Game, Batch(["w"]), successor, env.Clock.Now, 0.1, env.Game.ContinuityFocus(),
            null, record, env.Clock.Now);
        Assert.True(kept);
        Assert.Equal(new HashSet<string> { "w" }, env.Game.ActiveKeys);
        Assert.Equal("successor", record["reason"]!.GetValue<string>());

        var reasoned = new PendingInference(2, () => Task.FromResult(new InferenceResult("think",
            [new ActionSlice(0, 0, 0, ["w"])], new JsonObject { ["reasoning_emitted"] = true })));
        await reasoned.Task;
        record = new JsonObject();
        Assert.False(continuity.Handoff(env.Game, Batch(["w"]), reasoned, env.Clock.Now, 0.1,
            env.Game.ContinuityFocus(), null, record, env.Clock.Now));
        Assert.Equal("successor_reasoned", record["reason"]!.GetValue<string>());
    }

    /// <summary>推理迟迟不返回时，延长到预算耗尽后松开，并记录延长时长。</summary>
    [Fact]
    public void Handoff_StopsWhenBudgetElapses()
    {
        using var env = new TestEnvironment();
        var continuity = new ActionContinuity(
            new ContinuitySettings { Mode = ContinuityMode.Adaptive, VisualFeedback = false, MaxExtensionMs = 50 },
            Profile, env.Clock);
        env.Game.Step(Batch(["w"]), keepInputs: () => true);
        var never = new TaskCompletionSource<InferenceResult>();
        var successor = new PendingInference(1, () => never.Task);
        var observation = env.Game.ContinuityObservation(false);
        var record = new JsonObject();
        var now = env.Clock.Now;
        var kept = continuity.Handoff(env.Game, Batch(["w"]), successor, now, 10, env.Game.ContinuityFocus(),
            observation, record, now);
        Assert.False(kept);
        Assert.Equal("extension_budget_elapsed", record["reason"]!.GetValue<string>());
        Assert.True(record["extension"]!["duration_ms"]!.GetValue<double>() >= 30);
        // 与原版相同：交接不保留时由调用方（Step 的 finally）松开按键。
        Assert.Equal(new HashSet<string> { "w" }, env.Game.ActiveKeys);
        env.Game.ExecuteNoOp();
    }
}
