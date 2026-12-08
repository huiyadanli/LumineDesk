namespace LumineDesk.App.ViewModels;

/// <summary>思考列表中的一项。</summary>
/// <param name="Header">步号与时间。</param>
/// <param name="Text">思考内容。</param>
public sealed record ThoughtItem(string Header, string Text);
