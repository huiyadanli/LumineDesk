using System.Globalization;
using System.Net;

namespace LumineDesk.Infrastructure.ModelServer;

/// <summary>
/// 模型服务地址（原版 <c>normalize_endpoint</c> / <c>_service_route</c> / <c>_is_loopback</c>）。
/// </summary>
public static class ModelEndpoint
{
    /// <summary>聊天补全路径。</summary>
    public const string CompletionPath = "/chat/completions";

    /// <summary>
    /// 接受服务根地址、v1 根地址或完整的 /chat/completions 地址，统一为完整的聊天补全地址。
    /// </summary>
    /// <exception cref="ArgumentException">不是不带凭据、查询和片段的 HTTP(S) 地址，或端口超出范围。</exception>
    public static string Normalize(string value)
    {
        var raw = value.Trim();
        var (scheme, netloc, host, port, path) = Split(raw);
        if (scheme is not ("http" or "https") || string.IsNullOrEmpty(host) || netloc.Contains('@')
            || raw.IndexOfAny(['?', '#', '\\']) >= 0
            || raw.Any(ch => char.IsWhiteSpace(ch) || ch < 32 || ch == 127))
        {
            throw new ArgumentException("expected an HTTP or HTTPS server URL without credentials, query or fragment");
        }

        if (port is not null)
        {
            if (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                throw new ArgumentException($"Port could not be cast to integer value as '{port}'");
            }

            if (number is < 1 or > 65535)
            {
                throw new ArgumentException("server port is outside the supported range");
            }
        }

        path = path.TrimEnd('/');
        if (!path.EndsWith(CompletionPath, StringComparison.Ordinal))
        {
            if (!path.EndsWith("/v1", StringComparison.Ordinal))
            {
                path += "/v1";
            }

            path += CompletionPath;
        }

        return $"{scheme}://{netloc}{path}";
    }

    /// <summary>
    /// 由聊天补全地址得到同一服务的其他路由，如 /health、/reset（挂载点去掉 /chat/completions 和 /v1）。
    /// </summary>
    public static string ServiceRoute(string apiUrl, string suffix)
    {
        var (scheme, netloc, _, _, path) = Split(apiUrl);
        if (!path.EndsWith(CompletionPath, StringComparison.Ordinal))
        {
            throw new ArgumentException("Model API URL must end with /chat/completions");
        }

        var mount = path[..^CompletionPath.Length];
        if (mount.EndsWith("/v1", StringComparison.Ordinal))
        {
            mount = mount[..^3];
        }

        return $"{scheme}://{netloc}{mount}{suffix}";
    }

    /// <summary>主机名是否指向本机（localhost 或回环地址，含 IPv4 映射的 IPv6）。</summary>
    public static bool IsLoopback(string? hostname)
    {
        if (string.IsNullOrEmpty(hostname))
        {
            return false;
        }

        if (hostname.TrimEnd('.').Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!IPAddress.TryParse(hostname.Trim('[', ']'), out var address))
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return IPAddress.IsLoopback(address);
    }

    /// <summary>取出地址中的主机名。</summary>
    public static string? HostOf(string url) => Split(url).Host;

    /// <summary>
    /// 按 Python <c>urlsplit</c> 的方式拆分地址：协议（小写）、netloc 原文、主机名（小写）、端口原文、路径。
    /// </summary>
    private static (string Scheme, string Netloc, string? Host, string? Port, string Path) Split(string url)
    {
        var schemeEnd = url.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd <= 0)
        {
            return (string.Empty, string.Empty, null, null, url);
        }

        var scheme = url[..schemeEnd].ToLowerInvariant();
        var rest = url[(schemeEnd + 3)..];
        var pathStart = rest.IndexOfAny(['/', '?', '#']);
        var netloc = pathStart < 0 ? rest : rest[..pathStart];
        var path = pathStart < 0 ? string.Empty : rest[pathStart..];

        var hostPort = netloc[(netloc.LastIndexOf('@') + 1)..];
        string? host;
        string? port = null;
        if (hostPort.StartsWith('['))
        {
            var close = hostPort.IndexOf(']');
            host = close < 0 ? hostPort[1..] : hostPort[1..close];
            if (close >= 0 && close + 1 < hostPort.Length && hostPort[close + 1] == ':')
            {
                port = hostPort[(close + 2)..];
            }
        }
        else
        {
            var colon = hostPort.LastIndexOf(':');
            host = colon < 0 ? hostPort : hostPort[..colon];
            if (colon >= 0)
            {
                port = hostPort[(colon + 1)..];
            }
        }

        // Python 中空端口（如 "host:"）视为没有端口。
        if (port == string.Empty)
        {
            port = null;
        }

        return (scheme, netloc, string.IsNullOrEmpty(host) ? null : host.ToLowerInvariant(), port, path);
    }
}
