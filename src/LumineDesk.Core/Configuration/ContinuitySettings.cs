namespace LumineDesk.Core.Configuration;

/// <summary>
/// 动作交接设置（原版 <c>ContinuitySettings</c>），默认值与原版相同。
/// </summary>
public sealed record ContinuitySettings
{
    /// <summary>延长时长的上限（毫秒）。</summary>
    public const int MaxExtensionLimitMs = 250;

    /// <summary>交接模式。</summary>
    public ContinuityMode Mode { get; init; } = ContinuityMode.Default;

    /// <summary>自适应模式下单次最多延长的毫秒数，0~250。</summary>
    public int MaxExtensionMs { get; init; } = 180;

    /// <summary>是否检查画面持续运动；开启或关闭都要求画面新鲜且前台窗口不变。</summary>
    public bool VisualFeedback { get; init; } = true;

    /// <summary>校验取值范围，不合法时抛出异常。</summary>
    /// <exception cref="ArgumentException">取值超出范围。</exception>
    public ContinuitySettings Validate()
    {
        if (MaxExtensionMs is < 0 or > MaxExtensionLimitMs)
        {
            throw new ArgumentException($"max_extension_ms must be an integer between 0 and {MaxExtensionLimitMs}");
        }

        return this;
    }
}
