namespace LumineDesk.App.Views;

/// <summary>提示词窗口：承载 <see cref="PromptsPage"/>。</summary>
public partial class PromptsWindow
{
    /// <summary>创建提示词窗口。</summary>
    /// <param name="page">提示词页（单例，保留未保存的编辑）。</param>
    public PromptsWindow(PromptsPage page)
    {
        InitializeComponent();
        PageFrame.Content = page;
    }
}
