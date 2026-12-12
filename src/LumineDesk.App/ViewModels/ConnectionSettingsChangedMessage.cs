namespace LumineDesk.App.ViewModels;

/// <summary>模型服务的连接参数（模型名、超时、密钥等）在设置窗口中被修改，主窗口第 1 步需要作废旧的检查结果。</summary>
public sealed record ConnectionSettingsChangedMessage;
