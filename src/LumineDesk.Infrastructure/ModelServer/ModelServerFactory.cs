using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Infrastructure.ModelServer;

/// <summary>
/// 按设置创建 <see cref="LumineModelClient"/>，调试时创建 <see cref="MockModelServer"/>。
/// </summary>
public sealed class ModelServerFactory(ILoggerFactory loggerFactory) : IModelServerFactory
{
    /// <inheritdoc />
    public IModelServerConnection Create(ModelServerSettings settings)
    {
        return new LumineModelClient(settings, loggerFactory.CreateLogger<LumineModelClient>());
    }

    /// <inheritdoc />
    public IModelServerConnection CreateMock(bool reasoning) => new MockModelServer(reasoning);
}
