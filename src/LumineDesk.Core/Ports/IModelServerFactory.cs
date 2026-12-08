using LumineDesk.Core.Configuration;

namespace LumineDesk.Core.Ports;

/// <summary>
/// 按设置创建模型服务客户端（Infrastructure 实现）。
/// </summary>
public interface IModelServerFactory
{
    /// <summary>创建客户端，释放返回值时关闭连接。</summary>
    /// <exception cref="ArgumentException">服务地址不合法。</exception>
    IModelServerConnection Create(ModelServerSettings settings);

    /// <summary>创建进程内的模拟模型服务（调试界面用），不发送任何网络请求。</summary>
    /// <param name="reasoning">以 reasoning 模式（true）还是 instant 模式（false）运行。</param>
    IModelServerConnection CreateMock(bool reasoning);
}

/// <summary>
/// 一个可释放的模型服务连接。
/// </summary>
public interface IModelServerConnection : IModelServer, IDisposable;
