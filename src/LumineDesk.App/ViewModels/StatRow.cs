namespace LumineDesk.App.ViewModels;

/// <summary>统计表中的一行。</summary>
/// <param name="Name">名称。</param>
/// <param name="Value">取值。</param>
public sealed record StatRow(string Name, string Value);
