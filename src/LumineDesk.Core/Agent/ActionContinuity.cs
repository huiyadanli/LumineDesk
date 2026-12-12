using System.Text.Json.Nodes;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Agent;

/// <summary>
/// 自适应动作交接（原版 <c>ActionContinuity</c>）：批次结束而下一批推理尚未返回时，
/// 只保持已经按住、且在配置中声明为持续语义的按键，并用画面反馈限制延长。动作线程仍是唯一的输入拥有者。
/// </summary>
public sealed class ActionContinuity
{
    /// <summary>即使关闭画面反馈，也要求画面不超过该帧龄（秒）。</summary>
    public const double MaxFrameAge = 0.200;

    /// <summary>判定为场景突变的运动阈值。</summary>
    public const double SceneChangeMotion = 0.23;

    /// <summary>判定为画面停滞的运动阈值。</summary>
    public const double MinProgressMotion = 0.006;

    /// <summary>时钟。</summary>
    private readonly IClock _clock;

    /// <summary>创建交接器。</summary>
    /// <param name="settings">交接设置。</param>
    /// <param name="profile">按键语义表。</param>
    /// <param name="clock">时钟。</param>
    public ActionContinuity(ContinuitySettings settings, IReadOnlyDictionary<string, ActionKind> profile, IClock clock)
    {
        Settings = settings;
        _clock = clock;
        Continuous = profile.Where(pair => pair.Value == ActionKind.Continuous).Select(pair => pair.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>交接设置。</summary>
    public ContinuitySettings Settings { get; }

    /// <summary>声明为持续语义的按键。</summary>
    public IReadOnlySet<string> Continuous { get; }

    /// <summary>
    /// 可以延续的按键：最后两个切片都没有鼠标动作、只按持续语义的键，取这两个切片与当前按住键的交集（原版 <c>eligible</c>）。
    /// </summary>
    public IReadOnlySet<string> Eligible(IReadOnlyList<ActionSlice> action, IReadOnlySet<string> activeKeys)
    {
        var empty = new HashSet<string>(StringComparer.Ordinal);
        if (action.Count < 2)
        {
            return empty;
        }

        var tail = new[] { action[^2], action[^1] };
        if (tail.Any(slice => slice.HasMouse || slice.Keys.Any(key => !Continuous.Contains(key))))
        {
            return empty;
        }

        var result = new HashSet<string>(Continuous, StringComparer.Ordinal);
        result.IntersectWith(activeKeys);
        foreach (var slice in tail)
        {
            result.IntersectWith(slice.Keys);
        }

        return result;
    }

    /// <summary>延长的截止时刻：批次结束加最大延长时长，与请求时刻加预测延迟，取较早者。</summary>
    public double BudgetEnd(double batchFinishedAt, double requestedAt, double prediction)
    {
        return Math.Min(batchFinishedAt + Settings.MaxExtensionMs / 1000.0, requestedAt + prediction);
    }

    /// <summary>
    /// 检查画面快照是否可用于延长，可用返回 null，否则返回原因（原版 <c>invalid_observation</c>）。
    /// </summary>
    public string? InvalidObservation(double now, ContinuityObservation? previous, ContinuityObservation? current,
        bool requireMotion = false)
    {
        if (current is null || !(now - current.CapturedAt >= 0 && now - current.CapturedAt <= MaxFrameAge))
        {
            return "stale_observation";
        }

        if (previous is not null && !previous.SameGeometry(current))
        {
            return "scene_change";
        }

        if (Settings.VisualFeedback)
        {
            var motion = previous is null ? null : Motion(previous, current);
            if (motion is null)
            {
                return "missing_visual_feedback";
            }

            if (motion >= SceneChangeMotion)
            {
                return "scene_change";
            }

            if (requireMotion && (current.FrameId <= previous!.FrameId || motion < MinProgressMotion))
            {
                return "no_visual_progress";
            }
        }

        return null;
    }

    /// <summary>
    /// 批次结束时的交接判断（原版 <c>handoff</c>）：只保留已按住、且有持续意图的按键。
    /// </summary>
    /// <param name="game">游戏控制器。</param>
    /// <param name="action">刚执行完的批次。</param>
    /// <param name="successor">下一批的推理任务，可能为 null。</param>
    /// <param name="requestedAt">下一批请求的发出时刻。</param>
    /// <param name="prediction">预测的推理延迟（秒）。</param>
    /// <param name="focus">批次开始时的前台窗口。</param>
    /// <param name="observation">批次开始时的画面快照。</param>
    /// <param name="record">本批次的 continuity 记录，写入 reason 和 extension。</param>
    /// <param name="batchFinishedAt">批次最后一个切片结束的时刻。</param>
    /// <returns>是否保留按键交给下一批。</returns>
    public bool Handoff(GameController game, IReadOnlyList<ActionSlice> action, PendingInference? successor,
        double requestedAt, double prediction, nint focus, ContinuityObservation? observation, JsonObject record,
        double? batchFinishedAt = null)
    {
        var eligible = Eligible(action, game.ActiveKeys);
        game.ReleaseKeys(game.ActiveKeys.Where(key => !eligible.Contains(key)));
        double? started = null;
        var reason = "no_continuous_intent";
        try
        {
            if (eligible.Count == 0)
            {
                return false;
            }

            if (successor is null)
            {
                reason = "no_pending_inference";
                return false;
            }

            var pending = !successor.Task.IsCompleted;
            var deadline = BudgetEnd(batchFinishedAt ?? _clock.Now, requestedAt, prediction);
            var previous = game.ContinuityObservation(Settings.VisualFeedback);
            var now = _clock.Now;
            reason = InvalidObservation(now, pending ? observation : previous, previous, requireMotion: pending);
            if (reason is not null)
            {
                return false;
            }

            var motionReference = previous!;
            while (true)
            {
                if (game.Stop.IsSet)
                {
                    reason = "operator_stop";
                    return false;
                }

                if (focus == 0 || game.ContinuityFocus() != focus)
                {
                    reason = "focus_changed";
                    return false;
                }

                if (pending)
                {
                    if (_clock.Now >= deadline)
                    {
                        reason = "extension_budget_elapsed";
                        return false;
                    }

                    var current = game.ContinuityObservation(Settings.VisualFeedback);
                    now = _clock.Now;
                    reason = InvalidObservation(now, previous, current);
                    if (reason is not null)
                    {
                        return false;
                    }

                    if (current!.FrameId < previous!.FrameId)
                    {
                        reason = "stale_observation";
                        return false;
                    }

                    if (Settings.VisualFeedback && now - motionReference.CapturedAt >= MaxFrameAge)
                    {
                        reason = InvalidObservation(now, motionReference, current, requireMotion: true);
                        if (reason is not null)
                        {
                            return false;
                        }

                        motionReference = current;
                    }

                    previous = current;
                    now = _clock.Now;
                    if (now >= deadline)
                    {
                        reason = "extension_budget_elapsed";
                        return false;
                    }
                }

                if (successor.Task.IsCompleted)
                {
                    if (!successor.Task.IsCompletedSuccessfully)
                    {
                        reason = "inference_unavailable";
                        return false;
                    }

                    var next = successor.Task.Result;
                    if (next.Record.GetBool("reasoning_emitted"))
                    {
                        reason = "successor_reasoned";
                        return false;
                    }

                    var keep = new HashSet<string>(StringComparer.Ordinal);
                    if (next.Action.Count > 0 && !next.HasError)
                    {
                        keep.UnionWith(eligible);
                        keep.IntersectWith(next.Action[0].Keys);
                    }

                    game.ReleaseKeys(game.ActiveKeys.Where(key => !keep.Contains(key)));
                    reason = keep.Count > 0 ? "successor" : "successor_stopped_or_changed_intent";
                    return keep.Count > 0;
                }

                started ??= now;
                var timeout = Math.Max(0, Math.Min(0.012, deadline - now));
                successor.WaitFor(timeout);
            }
        }
        finally
        {
            record["reason"] = reason;
            if (started is { } extensionStarted)
            {
                var held = new JsonArray();
                foreach (var key in eligible.Order(StringComparer.Ordinal))
                {
                    held.Add(key);
                }

                record["extension"] = new JsonObject
                {
                    ["held_keys"] = held,
                    ["relative_motion"] = new JsonArray(0, 0, 0),
                    ["started_monotonic"] = extensionStarted,
                    ["duration_ms"] = (_clock.Now - extensionStarted) * 1000,
                };
            }
        }
    }

    /// <summary>两个签名的平均绝对差，归一化到 0~1；任一签名缺失或长度不同返回 null。</summary>
    private static double? Motion(ContinuityObservation previous, ContinuityObservation current)
    {
        if (previous.Signature.Length == 0 || previous.Signature.Length != current.Signature.Length)
        {
            return null;
        }

        long sum = 0;
        for (var index = 0; index < current.Signature.Length; index++)
        {
            sum += Math.Abs(previous.Signature[index] - current.Signature[index]);
        }

        return sum / (255.0 * current.Signature.Length);
    }
}
