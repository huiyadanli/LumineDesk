namespace LumineDesk.Core.Ports;

/// <summary>
/// 服务端通过 /health 的 <c>reasoning</c> 字段选定的评测模式，每种模式有自己的提示词结尾。
/// </summary>
public enum ModelMode
{
    /// <summary>Adaptive Thinking：需要时思考，保留稀疏的思考历史。</summary>
    Reasoning,

    /// <summary>Instant：只输出动作，滑动窗口保留最近的帧。</summary>
    Instant,
}

/// <summary>
/// <see cref="ModelMode"/> 的辅助方法。
/// </summary>
public static class ModelModeExtensions
{
    /// <summary>原版使用的模式名：reasoning / instant，也是 prompts/modes 下的文件名。</summary>
    public static string ToProtocolName(this ModelMode mode) => mode == ModelMode.Reasoning ? "reasoning" : "instant";
}
