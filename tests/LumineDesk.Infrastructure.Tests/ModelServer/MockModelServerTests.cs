using System.Text.Json.Nodes;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;
using LumineDesk.Infrastructure.ModelServer;

namespace LumineDesk.Infrastructure.Tests.ModelServer;

/// <summary>模拟模型服务：配置与回复的格式与真实服务一致，界面依赖的字段齐全。</summary>
public class MockModelServerTests
{
    /// <summary>连续请求的次数，足以覆盖思考、错误和无效输出几种情况。</summary>
    private const int Steps = 400;

    /// <summary>/health 的字段与真实服务校验后的字段相同，模式由构造参数决定。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CheckServerConfig_ReportsRequestedMode(bool reasoning)
    {
        using var server = new MockModelServer(reasoning, seed: 1) { SimulateLatency = false };
        var config = await server.CheckServerConfigAsync(CancellationToken.None);

        Assert.Equal(reasoning ? ModelMode.Reasoning : ModelMode.Instant, config.Mode);
        Assert.Equal(config.Mode, server.Mode);
        Assert.Equal(MockModelServer.MaxLen, config.MaxLen!.GetValue<int>());
        Assert.Equal(MockModelServer.ActionWindowFrames, config.ActionWindowFrames!.GetValue<int>());
        Assert.Equal(reasoning ? MockModelServer.ReasoningHistoryRounds : null, config.ReasoningHistoryRounds);
        Assert.Equal(reasoning, config.Values["reasoning"]!.GetValue<bool>());
    }

    /// <summary>reasoning 模式：回复可解析或为有意的无效输出，带思考、上下文和耗时；错误可重试。</summary>
    [Fact]
    public async Task Complete_Reasoning_ProducesProtocolReplies()
    {
        using var server = new MockModelServer(true, seed: 42) { SimulateLatency = false };
        await server.CheckServerConfigAsync(CancellationToken.None);
        await server.ResetAsync(CancellationToken.None);

        int thoughts = 0, invalid = 0, errors = 0;
        for (var index = 0; index < Steps; index++)
        {
            ModelReply reply;
            try
            {
                reply = await server.CompleteAsync(new ModelRequest("system", [1, 2, 3], index), CancellationToken.None);
            }
            catch (ModelServerException exception)
            {
                Assert.True(exception.Retryable);
                Assert.Equal(503, exception.HttpStatus);
                errors++;
                continue;
            }

            try
            {
                if (ActionProtocol.Parse(reply.Content).Thought.Length > 0)
                {
                    thoughts++;
                }
            }
            catch (ActionParseException)
            {
                invalid++;
            }

            // 界面读取的字段：服务端耗时、usage、思考历史与动作帧窗口。
            Assert.NotNull(reply.Timing["server_timing"]?["server_total_ms"]);
            Assert.NotNull(server.LastRequestTiming?["response_received_monotonic"]);
            Assert.True(reply.Usage!["usage"]!["prompt_tokens"]!.GetValue<int>() <= MockModelServer.MaxLen);
            var context = reply.ReasoningContext!;
            var history = context["history"]!.AsArray();
            Assert.True(history.Count <= MockModelServer.ReasoningHistoryRounds);
            Assert.All(history, pair => Assert.Equal("assistant", pair!.AsArray()[1]!["role"]!.GetValue<string>()));
            Assert.Equal(MockModelServer.ActionWindowFrames, context["action_window_frames"]!.GetValue<int>());
        }

        Assert.True(thoughts >= Steps / MockModelServer.ForceThinkingSteps);
        Assert.InRange(invalid, 1, Steps / 5);
        Assert.InRange(errors, 1, Steps / 5);
    }

    /// <summary>instant 模式：没有思考，也不返回 reasoning_context。</summary>
    [Fact]
    public async Task Complete_Instant_HasNoThoughtOrContext()
    {
        using var server = new MockModelServer(false, seed: 7) { SimulateLatency = false };
        await server.CheckServerConfigAsync(CancellationToken.None);
        for (var index = 0; index < 100; index++)
        {
            try
            {
                var reply = await server.CompleteAsync(new ModelRequest("system", null, index), CancellationToken.None);
                Assert.Null(reply.ReasoningContext);
                Assert.False(ActionProtocol.HasThoughtMarker(reply.Content));
            }
            catch (ModelServerException)
            {
            }
        }
    }

    /// <summary>停止时取消正在等待的请求。</summary>
    [Fact]
    public async Task Complete_Cancelled_Throws()
    {
        using var server = new MockModelServer(true, seed: 3);
        await server.CheckServerConfigAsync(CancellationToken.None);
        using var cancel = new CancellationTokenSource();
        var pending = server.CompleteAsync(new ModelRequest("system", null, 0), cancel.Token);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }
}
