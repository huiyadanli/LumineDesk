using System.Text.RegularExpressions;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Prompts;

namespace LumineDesk.Infrastructure.Storage;

/// <summary>
/// 提示词存储：内置提示词在程序目录的 prompts/（原版原样拷贝），用户覆盖保存在 User/prompts/games/。
/// </summary>
public sealed partial class PromptRepository : IPromptRepository
{
    /// <summary>内置游戏正文目录。</summary>
    private readonly string _builtInGames;

    /// <summary>内置模式结尾目录。</summary>
    private readonly string _builtInModes;

    /// <summary>用户覆盖目录。</summary>
    private readonly string _userGames;

    /// <summary>创建存储。</summary>
    /// <param name="builtInRoot">内置 prompts 目录（含 games 和 modes）。</param>
    /// <param name="userRoot">用户 prompts 目录。</param>
    public PromptRepository(string builtInRoot, string userRoot)
    {
        _builtInGames = Path.Combine(builtInRoot, "games");
        _builtInModes = Path.Combine(builtInRoot, "modes");
        _userGames = Path.Combine(userRoot, "games");
    }

    /// <inheritdoc />
    public IReadOnlyList<string> ListGames()
    {
        return Stems(_builtInGames).Union(Stems(_userGames), StringComparer.Ordinal)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <inheritdoc />
    public string GetGamePrompt(string game)
    {
        var userPath = UserPath(game);
        if (File.Exists(userPath))
        {
            return ReadText(userPath);
        }

        return GetDefaultGamePrompt(game) ?? throw new KeyNotFoundException($"No prompt for game '{game}'");
    }

    /// <inheritdoc />
    public string? GetDefaultGamePrompt(string game)
    {
        var path = Path.Combine(_builtInGames, FileName(game));
        return File.Exists(path) ? ReadText(path) : null;
    }

    /// <inheritdoc />
    public bool IsCustomized(string game) => File.Exists(UserPath(game));

    /// <inheritdoc />
    public void SaveGamePrompt(string game, string text)
    {
        AtomicFile.WriteAllText(UserPath(game), text);
    }

    /// <inheritdoc />
    public void RestoreDefault(string game)
    {
        var path = UserPath(game);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <inheritdoc />
    public string GetModeEnding(ModelMode mode, string game)
    {
        var path = Path.Combine(_builtInModes, SystemPromptBuilder.ModeFileName(mode, game));
        return File.Exists(path) ? ReadText(path) : throw new FileNotFoundException($"Mode prompt not found: {path}", path);
    }

    /// <summary>用户覆盖文件路径。</summary>
    private string UserPath(string game) => Path.Combine(_userGames, FileName(game));

    /// <summary>校验游戏名并返回文件名，禁止路径字符。</summary>
    /// <exception cref="ArgumentException">游戏名不合法。</exception>
    private static string FileName(string game)
    {
        if (!ValidName().IsMatch(game) || game.Trim('.').Length == 0)
        {
            throw new ArgumentException($"Invalid game name '{game}'; use letters, digits, '_', '-' or '.'");
        }

        return game + ".txt";
    }

    /// <summary>目录下所有 .txt 的文件名（不含扩展名）。</summary>
    private static IEnumerable<string> Stems(string directory)
    {
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.txt").Select(path => Path.GetFileNameWithoutExtension(path)!)
            : [];
    }

    /// <summary>读取 UTF-8 文本，自动去掉 BOM（原版 utf-8-sig）。</summary>
    private static string ReadText(string path) => File.ReadAllText(path);

    /// <summary>合法的游戏名。</summary>
    [GeneratedRegex(@"^[\p{L}\p{N}_\-. ]+$")]
    private static partial Regex ValidName();
}
