namespace LumineDesk.Core.Configuration;

/// <summary>
/// 模型服务连接设置（取代原版的 MODEL_* 环境变量），默认值与原版相同。
/// </summary>
public sealed class ModelServerSettings
{
    /// <summary>服务地址：服务根地址、v1 根地址或完整的 /chat/completions 地址。</summary>
    public string ApiUrl { get; set; } = "http://localhost:8000";

    /// <summary>请求中的模型名。</summary>
    public string ModelName { get; set; } = "Lumine2";

    /// <summary>Bearer Token，本地服务可留空；保存到磁盘时加密。</summary>
    public string? ApiKey { get; set; }

    /// <summary>单次回复的 token 上限。</summary>
    public int MaxTokens { get; set; } = 512;

    /// <summary>请求超时（秒）。</summary>
    public double TimeoutSeconds { get; set; } = 60.0;
}
