using CommunityToolkit.Mvvm.ComponentModel;
using LumineDesk.App.Localization;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 下拉框的一个选项。显示文本按译文键取，切换语言时通知 <see cref="Label"/> 变化，选项对象本身不变（下拉框的选中项不受影响）。
/// </summary>
/// <typeparam name="T">取值类型。</typeparam>
public sealed class Option<T> : ObservableObject
{
    /// <summary>翻译；固定文本的选项为 null。</summary>
    private readonly Translator? _translator;

    /// <summary>译文键，或固定文本。</summary>
    private readonly string _text;

    /// <summary>创建按译文显示的选项。</summary>
    /// <param name="value">取值。</param>
    /// <param name="key">译文键。</param>
    /// <param name="translator">翻译。</param>
    public Option(T value, string key, Translator translator)
    {
        Value = value;
        _text = key;
        _translator = translator;
        translator.LanguageChanged += (_, _) => OnPropertyChanged(nameof(Label));
    }

    /// <summary>创建显示固定文本的选项（如语言自身的名称）。</summary>
    /// <param name="value">取值。</param>
    /// <param name="label">显示文本。</param>
    public Option(T value, string label)
    {
        Value = value;
        _text = label;
    }

    /// <summary>取值。</summary>
    public T Value { get; }

    /// <summary>显示文本。</summary>
    public string Label => _translator?.Get(_text) ?? _text;
}
