using System.Text.Json.Nodes;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Infrastructure.ModelServer;

namespace LumineDesk.App.Tests;

/// <summary>可控制健康检查完成顺序的界面测试工厂，不发送 HTTP 请求。</summary>
internal sealed class UiModelServerFactory : IModelServerFactory
{
    /// <summary>本次健康检查的实现，默认使用无延迟的模拟服务。</summary>
    public Func<CancellationToken, Task<ServerConfig>>? Check { get; set; }

    /// <inheritdoc />
    public IModelServerConnection Create(ModelServerSettings settings) => new Connection(Check, true);

    /// <inheritdoc />
    public IModelServerConnection CreateMock(bool reasoning) => new Connection(Check, reasoning);

    /// <summary>除可控健康检查外，其余协议行为委托给已有的模拟服务。</summary>
    private sealed class Connection(Func<CancellationToken, Task<ServerConfig>>? check, bool reasoning) : IModelServerConnection
    {
        /// <summary>无真实网络和输入副作用的协议实现。</summary>
        private readonly MockModelServer _inner = new(reasoning) { SimulateLatency = false };

        /// <inheritdoc />
        public ModelMode? Mode => _inner.Mode;

        /// <inheritdoc />
        public string ApiUrl => _inner.ApiUrl;

        /// <inheritdoc />
        public JsonObject? LastRequestTiming => _inner.LastRequestTiming;

        /// <inheritdoc />
        public Task<ServerConfig> CheckServerConfigAsync(CancellationToken cancellationToken) =>
            check?.Invoke(cancellationToken) ?? _inner.CheckServerConfigAsync(cancellationToken);

        /// <inheritdoc />
        public Task ResetAsync(CancellationToken cancellationToken) => _inner.ResetAsync(cancellationToken);

        /// <inheritdoc />
        public Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken) =>
            _inner.CompleteAsync(request, cancellationToken);

        /// <inheritdoc />
        public void Dispose() => _inner.Dispose();
    }
}
