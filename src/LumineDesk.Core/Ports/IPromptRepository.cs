namespace LumineDesk.Core.Ports;

/// <summary>
/// 提示词存储（Infrastructure 实现）。内置提示词来自原版，用户可以覆盖游戏正文并随时恢复默认。
/// </summary>
public interface IPromptRepository
{
    /// <summary>所有游戏名（内置与用户新建的并集），按名称排序。</summary>
    IReadOnlyList<string> ListGames();

    /// <summary>当前生效的游戏正文：有用户覆盖时返回覆盖内容，否则返回内置内容。</summary>
    /// <exception cref="KeyNotFoundException">游戏不存在。</exception>
    string GetGamePrompt(string game);

    /// <summary>内置的游戏正文，用户新建的游戏返回 null。</summary>
    string? GetDefaultGamePrompt(string game);

    /// <summary>该游戏是否有用户覆盖。</summary>
    bool IsCustomized(string game);

    /// <summary>保存用户覆盖（也用于新建游戏）。</summary>
    void SaveGamePrompt(string game, string text);

    /// <summary>删除用户覆盖，恢复内置内容；用户新建的游戏会被删除。</summary>
    void RestoreDefault(string game);

    /// <summary>读取模式结尾。</summary>
    /// <param name="mode">服务端模式。</param>
    /// <param name="game">游戏名，决定结尾的语言。</param>
    string GetModeEnding(ModelMode mode, string game);
}
