namespace LumineDesk.Core.Configuration;

/// <summary>
/// 调试选项：用模拟的模型服务和游戏环境替换真实实现，不连服务、不开游戏也能跑完整的会话，用于调试界面和遮罩。
/// 全部默认关闭，并且只在本次运行有效：不写入设置文件，每次启动都是关闭的（见 SettingsStore）。
/// </summary>
public sealed class DebugSettings
{
    /// <summary>使用进程内的模拟模型服务，不发送 HTTP 请求。</summary>
    public bool MockModelServer { get; set; }

    /// <summary>模拟服务是否以 reasoning 模式运行（false 为 instant 模式）。默认关闭。</summary>
    public bool MockReasoning { get; set; }

    /// <summary>
    /// 使用模拟的游戏环境：画面由程序生成，键鼠输入只记录不发送，窗口始终视为在前台，
    /// 不检查窗口尺寸、不限制鼠标范围、不修改系统指针设置。
    /// </summary>
    public bool SimulateGame { get; set; }
}
