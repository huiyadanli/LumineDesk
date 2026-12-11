using CommunityToolkit.Mvvm.ComponentModel;
using LumineDesk.App.Localization;

namespace LumineDesk.App.ViewModels;

/// <summary>启动进度中一项的状态。</summary>
public enum StartProgressState
{
    /// <summary>尚未开始。</summary>
    Pending,

    /// <summary>进行中。</summary>
    Active,

    /// <summary>已完成。</summary>
    Done,

    /// <summary>在这一项失败。</summary>
    Failed,
}

/// <summary>主窗口启动进度中的一项（检查服务、重置上下文、准备截图和输入、切换到游戏）。</summary>
public sealed partial class StartProgressItem : ObservableObject
{
    /// <summary>翻译。</summary>
    private readonly Translator _translator;

    /// <summary>当前状态。</summary>
    [ObservableProperty]
    private StartProgressState _state;

    /// <summary>创建一项。</summary>
    /// <param name="key">译文键。</param>
    /// <param name="translator">翻译；切换语言后文字随之更新。</param>
    public StartProgressItem(string key, Translator translator)
    {
        Key = key;
        _translator = translator;
        translator.LanguageChanged += (_, _) => OnPropertyChanged(nameof(Label));
    }

    /// <summary>译文键。</summary>
    public string Key { get; }

    /// <summary>显示文字。</summary>
    public string Label => _translator.Get(Key);
}
