namespace LumineDesk.App.ViewModels;

/// <summary>服务连接检查的界面状态，不代表正在运行的会话连接。</summary>
public enum ServerConnectionState
{
    /// <summary>尚未检查，或连接设置已经改变。</summary>
    Idle,

    /// <summary>正在读取服务端配置。</summary>
    Checking,

    /// <summary>当前设置已通过连接检查。</summary>
    Connected,

    /// <summary>当前设置连接失败。</summary>
    Failed,
}
