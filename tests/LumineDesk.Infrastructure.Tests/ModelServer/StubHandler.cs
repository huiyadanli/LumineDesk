using System.Net;
using System.Text;

namespace LumineDesk.Infrastructure.Tests.ModelServer;

/// <summary>按请求路径返回预设响应，并保存收到的请求。</summary>
public sealed class StubHandler : HttpMessageHandler
{
    /// <summary>路径到响应的映射。</summary>
    private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = new();

    /// <summary>收到的请求：方法、地址、请求头、请求体。</summary>
    public List<(HttpMethod Method, Uri Uri, Dictionary<string, string> Headers, byte[] Body)> Requests { get; } = [];

    /// <summary>返回 JSON 的路由。</summary>
    public StubHandler Json(string path, string json, HttpStatusCode status = HttpStatusCode.OK,
        Action<HttpResponseMessage>? configure = null)
    {
        _routes[path] = () =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            configure?.Invoke(response);
            return response;
        };
        return this;
    }

    /// <summary>抛出异常的路由。</summary>
    public StubHandler Throw(string path, Exception exception)
    {
        _routes[path] = () => throw exception;
        return this;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
            .ToDictionary(pair => pair.Key, pair => string.Join(",", pair.Value), StringComparer.OrdinalIgnoreCase);
        Requests.Add((request.Method, request.RequestUri!, headers, body));
        return _routes.TryGetValue(request.RequestUri!.AbsolutePath, out var route)
            ? route()
            : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("missing") };
    }
}
