namespace LumineDesk.App.ViewModels;

/// <summary>新建或删除游戏后，通知运行页刷新游戏列表。</summary>
/// <param name="SelectGame">需要选中的游戏，为 null 时保持当前选择。</param>
public sealed record GamesChangedMessage(string? SelectGame);
