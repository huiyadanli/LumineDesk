using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace LumineDesk.App.Localization;

/// <summary>
/// XAML 中取译文：<c>Text="{l:Tr nav.home}"</c>。
/// 生成一个绑定到 <see cref="Translator"/> 索引器的单向绑定，切换语言时文字自动更新。
/// <see cref="Translator"/> 由组合根通过 <see cref="Translator.Install"/> 放进应用资源；找不到时（如设计器中）直接显示键。
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension : MarkupExtension
{
    /// <summary>创建空的扩展（XAML 需要）。</summary>
    public TrExtension()
    {
    }

    /// <summary>创建扩展。</summary>
    /// <param name="key">译文键。</param>
    public TrExtension(string key)
    {
        Key = key;
    }

    /// <summary>译文键。</summary>
    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (Application.Current?.TryFindResource(Translator.ResourceKey) is not Translator translator)
        {
            return Key;
        }

        // 键中的点号在索引器的方括号里不会被当作属性路径分隔符。
        var binding = new Binding($"[{Key}]") { Source = translator, Mode = BindingMode.OneWay };
        return binding.ProvideValue(serviceProvider);
    }
}
