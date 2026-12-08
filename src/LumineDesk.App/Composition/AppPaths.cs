using System.IO;

namespace LumineDesk.App.Composition;

/// <summary>
/// 程序使用的全部路径，都以程序所在目录为根（便携部署，不写 AppData）。
/// </summary>
/// <param name="BaseDirectory">程序所在目录。</param>
public sealed record AppPaths(string BaseDirectory)
{
    /// <summary>用户数据目录：设置、提示词覆盖、指针设置备份。</summary>
    public string UserDirectory => Path.Combine(BaseDirectory, "User");

    /// <summary>设置文件。</summary>
    public string SettingsFile => Path.Combine(UserDirectory, "settings.json");

    /// <summary>内置提示词（原版 prompts 目录）。</summary>
    public string BuiltInPrompts => Path.Combine(BaseDirectory, "prompts");

    /// <summary>用户提示词根目录（其下的 games 目录保存覆盖和新建的游戏）。</summary>
    public string UserPrompts => Path.Combine(UserDirectory, "prompts");

    /// <summary>修改指针设置前的备份，异常退出后下次启动据此还原。</summary>
    public string MouseBackupFile => Path.Combine(UserDirectory, "mouse_settings_backup.json");

    /// <summary>程序日志目录。</summary>
    public string LogDirectory => Path.Combine(BaseDirectory, "log");

    /// <summary>把相对路径解析到程序目录下，绝对路径原样返回。</summary>
    public string Resolve(string path) =>
        Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(BaseDirectory, path));
}
