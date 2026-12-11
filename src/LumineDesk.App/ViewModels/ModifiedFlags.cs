using CommunityToolkit.Mvvm.ComponentModel;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 高级参数中“与默认值不同”的标记，按属性名索引，供 XAML 用 <c>{Binding Modified[MaxTokens]}</c> 绑定。
/// </summary>
/// <param name="isModified">按属性名判断是否已修改。</param>
public sealed class ModifiedFlags(Func<string, bool> isModified) : ObservableObject
{
    /// <summary>指定属性是否与默认值不同。</summary>
    /// <param name="name">属性名。</param>
    public bool this[string name] => isModified(name);

    /// <summary>通知界面全部标记可能已变化。</summary>
    public void Refresh() => OnPropertyChanged("Item[]");
}
