namespace LumineDesk.App.ViewModels;

/// <summary>状态和延迟的语义色调，由视图映射为具体颜色（主窗口与遮罩各用一套）。</summary>
public enum StatusTone
{
    /// <summary>中性：就绪、已停止。</summary>
    Neutral,

    /// <summary>正常：运行中、延迟在预算内。</summary>
    Good,

    /// <summary>注意：暂停、重试、延迟偏高。</summary>
    Warning,

    /// <summary>严重：出错、延迟很高。</summary>
    Critical,
}
