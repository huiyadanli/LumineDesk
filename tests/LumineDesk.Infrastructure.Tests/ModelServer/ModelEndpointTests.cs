using System.Text.Json.Nodes;
using LumineDesk.Infrastructure.ModelServer;

namespace LumineDesk.Infrastructure.Tests.ModelServer;

/// <summary>服务地址处理，与原版 Python 实现对拍。</summary>
public class ModelEndpointTests
{
    /// <summary>原版生成的期望结果。</summary>
    private static readonly JsonObject Golden =
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "endpoint_golden.json")))!.AsObject();

    /// <summary>normalize_endpoint 的全部用例。</summary>
    public static IEnumerable<object[]> NormalizeCases() =>
        Golden["normalize"]!.AsArray().Select(item => new object[]
        {
            item!["input"]!.GetValue<string>(),
            item["output"]?.GetValue<string>() ?? string.Empty,
        });

    /// <summary>与原版 normalize_endpoint 输出一致；原版报错的输入同样报错。</summary>
    [Theory]
    [MemberData(nameof(NormalizeCases))]
    public void Normalize_MatchesOriginal(string input, string expected)
    {
        if (expected.Length == 0)
        {
            Assert.Throws<ArgumentException>(() => ModelEndpoint.Normalize(input));
        }
        else
        {
            Assert.Equal(expected, ModelEndpoint.Normalize(input));
        }
    }

    /// <summary>/health 路由与原版 _service_route 一致。</summary>
    [Fact]
    public void ServiceRoute_MatchesOriginal()
    {
        foreach (var item in Golden["routes"]!.AsArray())
        {
            Assert.Equal(item!["health"]!.GetValue<string>(),
                ModelEndpoint.ServiceRoute(item["api"]!.GetValue<string>(), "/health"));
        }

        Assert.Throws<ArgumentException>(() => ModelEndpoint.ServiceRoute("http://h/v1", "/health"));
    }

    /// <summary>回环判断与原版 _is_loopback 一致。</summary>
    [Fact]
    public void IsLoopback_MatchesOriginal()
    {
        foreach (var item in Golden["loopback"]!.AsArray())
        {
            var host = item!["host"]!.GetValue<string>();
            Assert.True(item["loopback"]!.GetValue<bool>() == ModelEndpoint.IsLoopback(host), host);
        }
    }
}
