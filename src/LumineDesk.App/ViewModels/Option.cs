namespace LumineDesk.App.ViewModels;

/// <summary>下拉框的一个选项。</summary>
/// <typeparam name="T">取值类型。</typeparam>
/// <param name="Value">取值。</param>
/// <param name="Label">显示文本。</param>
public sealed record Option<T>(T Value, string Label);
