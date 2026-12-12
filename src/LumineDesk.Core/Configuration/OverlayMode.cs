namespace LumineDesk.Core.Configuration;

/// <summary>遮罩的显示档位，Ctrl+F11 依次切换。</summary>
public enum OverlayMode
{
    /// <summary>不显示。</summary>
    Hidden,

    /// <summary>简洁：状态、最新思考、当前动作、主要延迟和上下文。</summary>
    Compact,

    /// <summary>详细：再加切片时间轴、延迟分解与折线图、健康数据。</summary>
    Detailed,
}
