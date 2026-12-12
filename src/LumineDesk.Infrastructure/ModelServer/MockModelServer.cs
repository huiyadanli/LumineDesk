using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;

namespace LumineDesk.Infrastructure.ModelServer;

/// <summary>
/// 进程内的模拟模型服务，用于不连真实服务时调试界面。不发送任何网络请求。
/// 回复符合动作协议，带有与真实服务同名的耗时、usage 和 reasoning_context 字段，
/// 并按固定概率产生延迟尖峰、可重试的 HTTP 错误和无效输出，让界面上的各种状态都能出现。
/// </summary>
public sealed class MockModelServer : IModelServerConnection
{
    /// <summary>模拟服务的地址，显示在界面和执行日志中。</summary>
    public const string MockApiUrl = "mock://lumine/v1/chat/completions";

    /// <summary>上下文最大长度（token）。取得较小，几分钟内就能看到占用变化。</summary>
    public const int MaxLen = 8192;

    /// <summary>动作帧窗口大小。</summary>
    public const int ActionWindowFrames = 20;

    /// <summary>reasoning 模式保留的思考轮数。</summary>
    public const int ReasoningHistoryRounds = 3;

    /// <summary>强制思考的步数间隔。</summary>
    public const int ForceThinkingSteps = 10;

    /// <summary>产生可重试 HTTP 错误的概率。</summary>
    private const double ErrorRate = 0.02;

    /// <summary>产生无法解析的输出的概率。</summary>
    private const double InvalidOutputRate = 0.03;

    /// <summary>延迟尖峰的概率。</summary>
    private const double SpikeRate = 0.05;

    /// <summary>reasoning 模式下非强制步骤主动思考的概率。</summary>
    private const double ThinkRate = 0.15;

    /// <summary>system prompt 与固定开销的 token 数。</summary>
    private const int BasePromptTokens = 1400;

    /// <summary>每帧图片的 token 数。</summary>
    private const int FrameTokens = 256;

    /// <summary>每轮保留的思考的 token 数。</summary>
    private const int ThoughtTokens = 90;

    /// <summary>模拟的思考内容，长度与真实服务的思考相当（几十到两百多字），用于检查遮罩的截断。</summary>
    private static readonly string[] Thoughts =
    [
        "前方有一个宝箱，先靠近再按 F 打开。",
        "回到大世界后，蓝色的任务指引出现在屏幕右侧。为了查看任务地点，我准备转动视角，朝指引方向观察。",
        "进入任务列表后，我注意到世界任务「不可使一切江河干涸」正在追踪。为了查看任务地点，我准备点击右下角的“任务道具”，打开地图确认地点，然后返回大世界继续完成世界任务。",
        "附近出现了三只丘丘人，其中一只举着木盾。我准备先切换到二号位角色释放元素战技聚怪，再切回主C用普通攻击收尾；如果血量低于一半，就先后撤拉开距离，等元素爆发充能完成再进场。",
        "体力快耗尽了，停止冲刺，步行前进。",
        "在晨曦酒庄内，我跟随左侧“沿着水流的方向前行”的任务提示也没什么进展，于是决定先退出任务指引，再去晨曦酒庄外看看能否找到宝箱。我准备先转动视角，再按快捷键Z打开“追踪目标”界面，取消当前任务的追踪，然后转动视角寻找晨曦酒庄外可能遗漏的宝箱，最后关闭界面返回大世界探索。",
        "剧情动画播放中，画面下方出现了对话文本，没有可以选择的选项。我准备等待动画结束，期间不进行任何移动或视角操作，避免误触跳过按钮。",
        "前面是悬崖，直接跳下去会摔伤。我准备向左沿着山脊绕行，寻找可以下去的斜坡；如果找不到，就爬到最高处打开风之翼滑翔到对面的传送锚点附近，再解锁它作为之后的落脚点。",
    ];

    /// <summary>移动时使用的按键组合。</summary>
    private static readonly string[] MoveKeys = ["W", "W", "W", "W Shift", "W A", "W D", "S", ""];

    /// <summary>偶尔加入的交互按键。</summary>
    private static readonly string[] ActionKeys = ["F", "E", "Space", "LB", "Q"];

    /// <summary>随机数。</summary>
    private readonly Random _random;

    /// <summary>以 reasoning 模式运行。</summary>
    private readonly bool _reasoning;

    /// <summary>保留的思考历史（reasoning 模式），每项为一对 user / assistant 消息。</summary>
    private readonly Queue<JsonArray> _history = new();

    /// <summary>自上次 reset 以来的请求数。</summary>
    private int _requests;

    /// <summary>距上次思考的步数。</summary>
    private int _stepsSinceThought;

    /// <summary>最近一次请求的耗时快照。</summary>
    private JsonObject? _lastRequestTiming;

    /// <summary>创建模拟服务。</summary>
    /// <param name="reasoning">以 reasoning 模式（true）还是 instant 模式（false）运行。</param>
    /// <param name="seed">随机种子，测试时固定；为 null 时随机。</param>
    public MockModelServer(bool reasoning, int? seed = null)
    {
        _reasoning = reasoning;
        _random = seed is { } value ? new Random(value) : new Random();
    }

    /// <inheritdoc />
    public string ApiUrl => MockApiUrl;

    /// <inheritdoc />
    public ModelMode? Mode { get; private set; }

    /// <inheritdoc />
    public JsonObject? LastRequestTiming => Volatile.Read(ref _lastRequestTiming);

    /// <summary>为 false 时不等待模拟延迟，测试用。</summary>
    public bool SimulateLatency { get; init; } = true;

    /// <inheritdoc />
    public async Task<ServerConfig> CheckServerConfigAsync(CancellationToken cancellationToken)
    {
        await DelayAsync(30, cancellationToken).ConfigureAwait(false);
        var mode = _reasoning ? ModelMode.Reasoning : ModelMode.Instant;

        // 字段与真实服务 /health 校验后记录的字段相同。
        var values = new JsonObject
        {
            ["reasoning"] = _reasoning,
            ["force_thinking_steps"] = ForceThinkingSteps,
            ["action_window_frames"] = ActionWindowFrames,
            ["max_len"] = MaxLen,
        };
        if (_reasoning)
        {
            values["reasoning_history_rounds"] = ReasoningHistoryRounds;
            values["reasoning_temperature"] = 0.6;
            values["reasoning_top_p"] = 0.95;
        }

        values["action_temperature"] = 0.3;
        values["action_top_p"] = 0.9;
        values["mock"] = true;

        Mode = mode;
        return new ServerConfig(mode, ForceThinkingSteps, ActionWindowFrames, MaxLen,
            _reasoning ? ReasoningHistoryRounds : null, values);
    }

    /// <inheritdoc />
    public async Task ResetAsync(CancellationToken cancellationToken)
    {
        Volatile.Write(ref _lastRequestTiming, null);
        await DelayAsync(20, cancellationToken).ConfigureAwait(false);
        _history.Clear();
        _requests = 0;
        _stepsSinceThought = 0;
    }

    /// <inheritdoc />
    public async Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        Volatile.Write(ref _lastRequestTiming, null);
        var requestBytes = request.SystemPrompt.Length + (request.Jpeg?.Length ?? 0) * 4 / 3 + 256;
        var timing = new JsonObject
        {
            ["request_id"] = Guid.NewGuid().ToString("N"),
            ["request_bytes"] = requestBytes,
            ["request_json_encode_ms"] = 0.3 + _random.NextDouble() * 0.4,
            ["request_started_at_unix"] = UnixNow(),
            ["request_started_monotonic"] = MonotonicNow(),
        };
        Publish(timing);

        // 1. 模拟延迟：服务端耗时 + 网络开销，偶尔出现尖峰。
        var serverMs = 90 + _random.NextDouble() * 70;
        if (_random.NextDouble() < SpikeRate)
        {
            serverMs += 300 + _random.NextDouble() * 500;
        }

        var networkMs = 4 + _random.NextDouble() * 12;
        try
        {
            await DelayAsync(serverMs + networkMs, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            timing["response_received_at_unix"] = UnixNow();
            timing["response_received_monotonic"] = MonotonicNow();
            Publish(timing);
        }

        // 2. 偶尔返回可重试的错误（与真实服务 503 的分类相同），用于观察重试退避。
        if (_random.NextDouble() < ErrorRate)
        {
            throw new ModelServerException("Model API HTTP 503: mock server is overloaded", true, "HTTPError", 503,
                Snapshot(timing));
        }

        // 3. 生成回复。
        _requests++;
        var thinking = _reasoning && (_stepsSinceThought + 1 >= ForceThinkingSteps || _random.NextDouble() < ThinkRate);
        var content = _random.NextDouble() < InvalidOutputRate ? InvalidOutput() : ValidOutput(thinking);
        _stepsSinceThought = thinking ? 0 : _stepsSinceThought + 1;

        var completionTokens = thinking ? 60 + _random.Next(60) : 18 + _random.Next(8);
        var frames = Math.Min(_requests, ActionWindowFrames);
        var promptTokens = BasePromptTokens + frames * FrameTokens + _history.Count * ThoughtTokens;
        timing["response_bytes"] = Encoding.UTF8.GetByteCount(content) + 400;
        timing["server_timing"] = new JsonObject { ["server_total_ms"] = serverMs };
        timing["response_json_decode_ms"] = 0.05 + _random.NextDouble() * 0.1;
        Publish(timing);

        var usage = new JsonObject
        {
            ["usage"] = new JsonObject
            {
                ["prompt_tokens"] = promptTokens,
                ["completion_tokens"] = completionTokens,
                ["total_tokens"] = promptTokens + completionTokens,
            },
            ["_latency_ms"] = serverMs - 2 - _random.NextDouble() * 3,
            ["_gpu_wall_ms"] = serverMs * (0.75 + _random.NextDouble() * 0.15),
            ["finish_reason"] = "stop",
        };

        if (!_reasoning)
        {
            return new ModelReply(content, Snapshot(timing), null, usage);
        }

        // 4. reasoning 模式：返回本次使用的思考历史（不含本轮），本轮有思考时再加入历史。
        var context = new JsonObject
        {
            ["history"] = new JsonArray(_history.Select(pair => (JsonNode)pair.DeepClone()).ToArray()),
            ["history_rounds"] = _history.Count,
            ["reasoning_history_rounds"] = ReasoningHistoryRounds,
            ["action_frames_before_current"] = Math.Min(_requests - 1, ActionWindowFrames),
            ["action_window_frames"] = ActionWindowFrames,
        };
        if (thinking)
        {
            _history.Enqueue(HistoryPair(request.ObservationIndex, content));
            while (_history.Count > ReasoningHistoryRounds)
            {
                _history.Dequeue();
            }
        }

        return new ModelReply(content, Snapshot(timing), context, usage);
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <summary>生成一条合法的回复：可选的思考段 + 一个带 6 个键盘切片的动作块。</summary>
    private string ValidOutput(bool thinking)
    {
        var builder = new StringBuilder();
        if (thinking)
        {
            builder.Append(ActionProtocol.ThoughtStart)
                .Append(Thoughts[_random.Next(Thoughts.Length)])
                .Append(ActionProtocol.ThoughtEnd);
        }

        // 视角以小幅水平转动为主，偶尔大幅转身。
        var dx = _random.NextDouble() < 0.1 ? _random.Next(-1200, 1201) : _random.Next(-160, 161);
        var dy = _random.Next(-40, 41);
        var wheel = _random.NextDouble() < 0.03 ? _random.Next(-2, 3) : 0;
        builder.Append(ActionProtocol.ActionStart).Append(dx).Append(' ').Append(dy).Append(' ').Append(wheel);

        var move = MoveKeys[_random.Next(MoveKeys.Length)];
        var actionSlice = _random.NextDouble() < 0.2 ? _random.Next(ActionTiming.NumChunk) : -1;
        for (var index = 0; index < ActionTiming.NumChunk; index++)
        {
            builder.Append(ActionProtocol.ActionSeparator).Append(move);
            if (index == actionSlice)
            {
                builder.Append(move.Length > 0 ? " " : string.Empty).Append(ActionKeys[_random.Next(ActionKeys.Length)]);
            }
        }

        return builder.Append(ActionProtocol.ActionEnd).ToString();
    }

    /// <summary>生成一条无法解析的回复（缺少动作块结束标记）。</summary>
    private string InvalidOutput() =>
        $"{ActionProtocol.ActionStart}0 0 0{ActionProtocol.ActionSeparator}W{ActionProtocol.ActionSeparator}W";

    /// <summary>生成一轮思考历史：user 消息中的图片已替换为占位，与真实服务的格式相同。</summary>
    private static JsonArray HistoryPair(int observationIndex, string content) => new(
        new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "image_ref", ["observation_index"] = observationIndex }),
            ["observation_index"] = observationIndex,
        },
        new JsonObject { ["role"] = "assistant", ["content"] = content });

    /// <summary>等待模拟延迟，可被取消。</summary>
    private Task DelayAsync(double milliseconds, CancellationToken cancellationToken) =>
        SimulateLatency
            ? Task.Delay(TimeSpan.FromMilliseconds(milliseconds), cancellationToken)
            : cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;

    /// <summary>发布不可变的耗时快照。</summary>
    private void Publish(JsonObject timing) => Volatile.Write(ref _lastRequestTiming, Snapshot(timing));

    /// <summary>复制耗时记录。</summary>
    private static JsonObject Snapshot(JsonObject timing) => (JsonObject)timing.DeepClone();

    /// <summary>当前 Unix 时间（秒）。</summary>
    private static double UnixNow() => (DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds;

    /// <summary>当前单调时间（秒），与 Core 的 SystemClock 一致。</summary>
    private static double MonotonicNow() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
}
