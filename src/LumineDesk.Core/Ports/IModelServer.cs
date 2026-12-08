using System.Text.Json.Nodes;

namespace LumineDesk.Core.Ports;

/// <summary>
/// 模型服务（Infrastructure 实现，原版 <c>ModelClient</c>）。同一时刻最多一个请求。
/// </summary>
public interface IModelServer
{
    /// <summary>服务端选定的模式，<see cref="CheckServerConfigAsync"/> 之前为 null。</summary>
    ModelMode? Mode { get; }

    /// <summary>归一化后的 /chat/completions 地址。</summary>
    string ApiUrl { get; }

    /// <summary>最近一次请求的传输耗时快照（原版 <c>last_request_timing</c>），用于记录被中断的请求。</summary>
    JsonObject? LastRequestTiming { get; }

    /// <summary>读取并校验 /health，确定模式。</summary>
    /// <exception cref="ModelServerException">服务不可用或配置不完整。</exception>
    Task<ServerConfig> CheckServerConfigAsync(CancellationToken cancellationToken);

    /// <summary>POST /reset，清空服务端的历史和 KV cache。</summary>
    Task ResetAsync(CancellationToken cancellationToken);

    /// <summary>发送一帧并取得回复。</summary>
    /// <exception cref="ModelServerException">请求失败。</exception>
    Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken);
}
