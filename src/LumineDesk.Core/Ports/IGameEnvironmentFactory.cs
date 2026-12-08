namespace LumineDesk.Core.Ports;

/// <summary>
/// 创建游戏环境（Platform 实现）。
/// </summary>
public interface IGameEnvironmentFactory
{
    /// <summary>
    /// 检查窗口能否用于运行：存在、可见，且客户区为 1920×1080 物理像素。
    /// </summary>
    /// <returns>可以使用时返回 null，否则返回原因。</returns>
    string? ValidateWindow(nint windowHandle);

    /// <summary>
    /// 校验窗口（客户区必须为 1920×1080 物理像素）并创建环境。
    /// </summary>
    /// <exception cref="InvalidOperationException">窗口不存在或尺寸不符合要求。</exception>
    IGameEnvironment Create(GameEnvironmentRequest request);
}
