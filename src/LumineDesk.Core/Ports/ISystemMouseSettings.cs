namespace LumineDesk.Core.Ports;

/// <summary>
/// 系统鼠标设置（Platform 实现）：运行期间关闭“提高指针精确度”并把指针速度设为 10。
/// </summary>
public interface ISystemMouseSettings
{
    /// <summary>应用运行所需的设置，释放返回值时还原。</summary>
    IDisposable Apply();
}
