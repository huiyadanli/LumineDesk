using System.Net;
using System.Text.Json.Nodes;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Infrastructure.ModelServer;
using Microsoft.Extensions.Logging.Abstractions;

namespace LumineDesk.Infrastructure.Tests.ModelServer;

/// <summary>模型服务客户端：请求格式、/health 校验、错误分类与耗时。</summary>
public class LumineModelClientTests
{
    /// <summary>instant 模式的 /health。</summary>
    private const string InstantHealth =
        """{"reasoning": false, "force_thinking_steps": 0, "action_window_frames": 120, "max_len": 131072, "action_temperature": 0.7, "extra": 1}""";

    /// <summary>reasoning 模式的 /health。</summary>
    private const string ReasoningHealth =
        """{"reasoning": true, "force_thinking_steps": 120, "action_window_frames": 120, "max_len": 131072, "reasoning_history_rounds": 15}""";

    /// <summary>普通回复。</summary>
    private const string Reply =
        """{"choices": [{"message": {"content": "<|action_start|>0 0 0<|action_end|>"}, "finish_reason": "stop"}], "usage": {"prompt_tokens": 10}, "_latency_ms": 12.5}""";

    /// <summary>创建客户端。</summary>
    private static LumineModelClient Create(StubHandler handler, string? apiKey = null) =>
        new(new ModelServerSettings { ApiUrl = "http://localhost:8000", ApiKey = apiKey }, NullLogger.Instance, handler);

    /// <summary>instant 模式：/health 只保留需要的字段，请求体带 action_only，不带观察序号。</summary>
    [Fact]
    public async Task Instant_RequestShape()
    {
        var handler = new StubHandler().Json("/health", InstantHealth).Json("/v1/chat/completions", Reply,
            configure: response => response.Headers.TryAddWithoutValidation("X-Evaluation-Timing", """{"queue_ms": 1.5}"""));
        using var client = Create(handler, apiKey: "secret");
        var config = await client.CheckServerConfigAsync(CancellationToken.None);
        Assert.Equal(ModelMode.Instant, config.Mode);
        Assert.Null(config.ReasoningHistoryRounds);
        Assert.False(config.Values.ContainsKey("extra"));
        Assert.True(config.Values.ContainsKey("action_temperature"));

        var reply = await client.CompleteAsync(new ModelRequest("系统", [1, 2, 3], 7), CancellationToken.None);
        Assert.Equal("<|action_start|>0 0 0<|action_end|>", reply.Content);
        Assert.Null(reply.ReasoningContext);
        Assert.Equal(12.5, reply.Usage!["_latency_ms"]!.GetValue<double>());
        Assert.Equal("stop", reply.Usage["finish_reason"]!.GetValue<string>());

        var request = handler.Requests[^1];
        Assert.Equal("Bearer secret", request.Headers["Authorization"]);
        Assert.Equal(32, request.Headers["X-Evaluation-Request-Id"].Length);
        var body = JsonNode.Parse(request.Body)!.AsObject();
        Assert.Equal(["model", "messages", "max_tokens", "stream", "action_only"], body.Select(pair => pair.Key));
        Assert.Equal("系统", body["messages"]![0]!["content"]!.GetValue<string>());
        var user = body["messages"]![1]!.AsObject();
        Assert.False(user.ContainsKey("observation_index"));
        Assert.Equal("data:image/jpeg;base64,AQID", user["content"]![0]!["image_url"]!.GetValue<string>());
        Assert.Contains("系统", System.Text.Encoding.UTF8.GetString(request.Body));

        var timing = reply.Timing!;
        Assert.Equal(request.Headers["X-Evaluation-Request-Id"], timing["request_id"]!.GetValue<string>());
        Assert.Equal(request.Body.Length, timing["request_bytes"]!.GetValue<int>());
        Assert.Equal(1.5, timing["server_timing"]!["queue_ms"]!.GetValue<double>());
        foreach (var key in new[] { "request_started_at_unix", "response_received_at_unix", "request_started_monotonic",
                     "response_received_monotonic", "response_bytes", "request_json_encode_ms", "response_json_decode_ms" })
        {
            Assert.True(timing.ContainsKey(key), key);
        }

        Assert.Equal(timing.ToJsonString(), client.LastRequestTiming!.ToJsonString());
    }

    /// <summary>reasoning 模式：带观察序号和 include_reasoning_context，返回服务端上下文。</summary>
    [Fact]
    public async Task Reasoning_RequestShapeAndContext()
    {
        var handler = new StubHandler().Json("/health", ReasoningHealth).Json("/v1/chat/completions",
            """{"choices": [{"message": {"content": [{"type": "text", "text": "a"}, {"type": "text", "text": "b"}]}}], "reasoning_context": {"history": [], "history_rounds": 0}}""");
        using var client = Create(handler);
        var config = await client.CheckServerConfigAsync(CancellationToken.None);
        Assert.Equal(15, config.ReasoningHistoryRounds);

        var reply = await client.CompleteAsync(new ModelRequest("s", null, 3), CancellationToken.None);
        Assert.Equal("ab", reply.Content);
        Assert.NotNull(reply.ReasoningContext);
        var body = JsonNode.Parse(handler.Requests[^1].Body)!.AsObject();
        Assert.True(body["include_reasoning_context"]!.GetValue<bool>());
        Assert.Equal(3, body["messages"]![1]!["observation_index"]!.GetValue<int>());
        Assert.Empty(body["messages"]![1]!["content"]!.AsArray());
        Assert.False(handler.Requests[^1].Headers.ContainsKey("Authorization"));
    }

    /// <summary>/health 缺少字段或类型不对时报不可重试的错误。</summary>
    [Theory]
    [InlineData("""{"force_thinking_steps": 0, "action_window_frames": 1, "max_len": 1}""")]
    [InlineData("""{"reasoning": 1, "force_thinking_steps": 0, "action_window_frames": 1, "max_len": 1}""")]
    [InlineData("""{"reasoning": false, "action_window_frames": 1, "max_len": 1}""")]
    [InlineData("""{"reasoning": true, "force_thinking_steps": 0, "action_window_frames": 1, "max_len": 1}""")]
    [InlineData("""{"reasoning": true, "force_thinking_steps": 0, "action_window_frames": 1, "max_len": 1, "reasoning_history_rounds": -1}""")]
    [InlineData("""{"reasoning": false, "force_thinking_steps": true, "action_window_frames": 1, "max_len": 1}""")]
    [InlineData("[]")]
    public async Task Health_RejectsInvalidConfig(string health)
    {
        using var client = Create(new StubHandler().Json("/health", health));
        var error = await Assert.ThrowsAsync<ModelServerException>(() => client.CheckServerConfigAsync(CancellationToken.None));
        Assert.False(error.Retryable);
    }

    /// <summary>HTTP 状态码分类：408/429/5xx 与 409 slot busy 可重试，3xx 与其他 4xx 不可重试。</summary>
    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "down", true)]
    [InlineData(HttpStatusCode.TooManyRequests, "slow", true)]
    [InlineData(HttpStatusCode.RequestTimeout, "t", true)]
    [InlineData(HttpStatusCode.Conflict, "Slot is busy", true)]
    [InlineData(HttpStatusCode.Conflict, "other", false)]
    [InlineData(HttpStatusCode.BadRequest, "bad", false)]
    [InlineData(HttpStatusCode.Found, "", false)]
    public async Task Complete_ClassifiesHttpErrors(HttpStatusCode status, string body, bool retryable)
    {
        var handler = new StubHandler().Json("/health", InstantHealth).Json("/v1/chat/completions", body, status);
        using var client = Create(handler);
        await client.CheckServerConfigAsync(CancellationToken.None);
        var error = await Assert.ThrowsAsync<ModelServerException>(() =>
            client.CompleteAsync(new ModelRequest("s", null, 0), CancellationToken.None));
        Assert.Equal(retryable, error.Retryable);
        Assert.Equal((int)status, error.HttpStatus);
        Assert.NotNull(error.Timing?["response_received_at_unix"]);
    }

    /// <summary>传输错误和损坏的 JSON 可重试；空回复和非预期结构不可重试。</summary>
    [Fact]
    public async Task Complete_ClassifiesBodyErrors()
    {
        async Task<ModelServerException> Fail(StubHandler handler)
        {
            handler.Json("/health", InstantHealth);
            using var client = Create(handler);
            await client.CheckServerConfigAsync(CancellationToken.None);
            return await Assert.ThrowsAsync<ModelServerException>(() =>
                client.CompleteAsync(new ModelRequest("s", null, 0), CancellationToken.None));
        }

        Assert.True((await Fail(new StubHandler().Throw("/v1/chat/completions", new HttpRequestException("refused")))).Retryable);
        var json = await Fail(new StubHandler().Json("/v1/chat/completions", "{not json"));
        Assert.True(json.Retryable);
        Assert.Equal("JSONDecodeError", json.ErrorType);
        Assert.False((await Fail(new StubHandler().Json("/v1/chat/completions", """{"choices": [{"message": {"content": "  "}}]}"""))).Retryable);
        Assert.False((await Fail(new StubHandler().Json("/v1/chat/completions", """{"choices": []}"""))).Retryable);
        Assert.False((await Fail(new StubHandler().Json("/v1/chat/completions", """{"choices": [{"message": {}}]}"""))).Retryable);
    }

    /// <summary>reasoning 模式下缺少 reasoning_context 时不可重试。</summary>
    [Fact]
    public async Task Reasoning_RequiresContext()
    {
        var handler = new StubHandler().Json("/health", ReasoningHealth).Json("/v1/chat/completions", Reply);
        using var client = Create(handler);
        await client.CheckServerConfigAsync(CancellationToken.None);
        var error = await Assert.ThrowsAsync<ModelServerException>(() =>
            client.CompleteAsync(new ModelRequest("s", null, 0), CancellationToken.None));
        Assert.False(error.Retryable);
    }

    /// <summary>reset 发 POST 到 /reset；失败时保留可重试标记。</summary>
    [Fact]
    public async Task Reset_PostsToResetRoute()
    {
        var handler = new StubHandler().Json("/reset", "{}");
        using (var client = Create(handler))
        {
            await client.ResetAsync(CancellationToken.None);
        }

        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.Equal("http://localhost:8000/reset", handler.Requests[0].Uri.ToString());

        using var failing = Create(new StubHandler().Json("/reset", "busy", HttpStatusCode.ServiceUnavailable));
        var error = await Assert.ThrowsAsync<ModelServerException>(() => failing.ResetAsync(CancellationToken.None));
        Assert.True(error.Retryable);
        Assert.StartsWith("Server reset failed", error.Message);
    }

    /// <summary>调用方取消时抛出取消异常，而不是转换为模型错误。</summary>
    [Fact]
    public async Task Complete_PropagatesCancellation()
    {
        var handler = new StubHandler().Json("/health", InstantHealth).Throw("/v1/chat/completions", new TaskCanceledException());
        using var client = Create(handler);
        await client.CheckServerConfigAsync(CancellationToken.None);
        using var source = new CancellationTokenSource();
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.CompleteAsync(new ModelRequest("s", null, 0), source.Token));
    }
}
