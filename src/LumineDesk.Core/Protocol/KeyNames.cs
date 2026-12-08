namespace LumineDesk.Core.Protocol;

/// <summary>
/// 协议按键名与规范按键名的映射（原版 <c>FORMAT_MAPPING</c> 与 <c>canonical_key</c>）。
/// 规范按键名是输入层使用的名字：字母数字小写，鼠标键为 <c>LMB</c> / <c>MMB</c> / <c>RMB</c>。
/// </summary>
public static class KeyNames
{
    /// <summary>鼠标左键。</summary>
    public const string LeftMouse = "LMB";

    /// <summary>鼠标中键。</summary>
    public const string MiddleMouse = "MMB";

    /// <summary>鼠标右键。</summary>
    public const string RightMouse = "RMB";

    /// <summary>三个鼠标按键的规范名。</summary>
    public static IReadOnlySet<string> MouseButtons { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        LeftMouse, MiddleMouse, RightMouse,
    };

    /// <summary>
    /// 原版 <c>FORMAT_MAPPING</c>，顺序与原版一致：提示词中的按键名 → 规范按键名。
    /// </summary>
    private static readonly (string Name, string Canonical)[] FormatMapping =
    [
        ("LB", "LMB"), ("RB", "RMB"), ("MB", "MMB"),
        ("Zero", "0"), ("One", "1"), ("Two", "2"), ("Three", "3"), ("Four", "4"),
        ("Five", "5"), ("Six", "6"), ("Seven", "7"), ("Eight", "8"), ("Nine", "9"),
        ("A", "a"), ("B", "b"), ("C", "c"), ("D", "d"), ("E", "e"), ("F", "f"), ("G", "g"),
        ("H", "h"), ("I", "i"), ("J", "j"), ("K", "k"), ("L", "l"), ("M", "m"), ("N", "n"),
        ("O", "o"), ("P", "p"), ("Q", "q"), ("R", "r"), ("S", "s"), ("T", "t"), ("U", "u"),
        ("V", "v"), ("W", "w"), ("X", "x"), ("Y", "y"), ("Z", "z"),
        ("F1", "f1"), ("F2", "f2"), ("F3", "f3"), ("F4", "f4"), ("F5", "f5"), ("F6", "f6"),
        ("F7", "f7"), ("F8", "f8"), ("F9", "f9"), ("F10", "f10"), ("F11", "f11"), ("F12", "f12"),
        ("Caps", "capslock"), ("Esc", "esc"), ("Escape", "esc"),
        ("Alt", "alt"), ("Ctrl", "ctrl"), ("Shift", "shift"),
        ("LALT", "alt"), ("LCTRL", "ctrl"), ("LSHIFT", "shift"),
        ("RAlt", "altright"), ("RCtrl", "ctrlright"), ("RShift", "shiftright"),
        ("Space", "space"), ("Tab", "tab"), ("Backspace", "backspace"), ("Enter", "enter"),
        ("PrintScreen", "printscreen"), ("Insert", "insert"), ("Delete", "delete"),
        ("PageUp", "pageup"), ("PageDown", "pagedown"), ("End", "end"), ("Home", "home"),
        ("Left", "left"), ("Up", "up"), ("Right", "right"), ("Down", "down"),
        (";", ";"), ("=", "="), (",", ","), ("-", "-"), (".", "."), ("/", "/"), ("`", "`"),
        ("[", "["), ("\\", "\\"), ("]", "]"), ("'", "'"),
    ];

    /// <summary>协议支持的全部规范按键名（去重，含鼠标键）。</summary>
    public static IReadOnlyList<string> CanonicalNames { get; } =
        FormatMapping.Select(pair => pair.Canonical).Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>
    /// 大小写不敏感的查找表（原版 <c>_KEY_NAMES</c>）：先放协议名，再放规范名本身。
    /// </summary>
    private static readonly Dictionary<string, string> Lookup = BuildLookup();

    /// <summary>
    /// 把协议按键名（大小写不敏感，如 "W"、"Shift"、"LB"）映射为规范按键名。
    /// </summary>
    /// <exception cref="ActionParseException">不支持的按键名。</exception>
    public static string Canonical(string name)
    {
        if (Lookup.TryGetValue(name.ToLowerInvariant(), out var canonical))
        {
            return canonical;
        }

        throw new ActionParseException($"Unsupported action key: '{name}'");
    }

    /// <summary>尝试把按键名映射为规范名，失败返回 false。</summary>
    public static bool TryCanonical(string name, out string canonical)
    {
        return Lookup.TryGetValue(name.ToLowerInvariant(), out canonical!);
    }

    /// <summary>构建查找表，顺序与原版相同：协议名在前，规范名覆盖在后。</summary>
    private static Dictionary<string, string> BuildLookup()
    {
        var lookup = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, canonical) in FormatMapping)
        {
            lookup[name.ToLowerInvariant()] = canonical;
        }

        foreach (var (_, canonical) in FormatMapping)
        {
            lookup[canonical.ToLowerInvariant()] = canonical;
        }

        return lookup;
    }
}
