using System.ComponentModel;
using System.Globalization;
using System.Windows;

namespace LumineDesk.App.Localization;

/// <summary>
/// 界面翻译：持有全部语言包和当前语言，按键取译文。
/// <list type="bullet">
/// <item>XAML 通过 <see cref="TrExtension"/> 绑定索引器 <c>[key]</c>；切换语言时触发 <c>Item[]</c> 变更，界面上的文字立即更新。</item>
/// <item>ViewModel 通过构造函数拿到本对象，用 <see cref="Get"/> 和 <see cref="Format"/> 生成文字，并在 <see cref="LanguageChanged"/> 时重新生成。</item>
/// <item>当前语言缺少的键依次回退到 <see cref="FallbackLanguage"/> 和键本身，并记入 <see cref="MissingKeys"/>（测试据此检查拼写）。</item>
/// </list>
/// 只在界面线程上使用。
/// </summary>
public sealed class Translator : INotifyPropertyChanged
{
    /// <summary>注册到 <see cref="Application.Resources"/> 时使用的键，<see cref="TrExtension"/> 按这个键查找。</summary>
    public const string ResourceKey = "LumineDesk.Translator";

    /// <summary>回退语言（编写界面时使用的语言，译文最全）。</summary>
    public const string FallbackLanguage = "zh-CN";

    /// <summary>非中文系统默认使用的语言。</summary>
    public const string DefaultForeignLanguage = "en-US";

    /// <summary>内置语言包的资源名前缀（见项目文件中的 EmbeddedResource）。</summary>
    private const string ResourcePrefix = "LumineDesk.Languages.";

    /// <summary>全部语言包，键为语言代码（不区分大小写）。</summary>
    private readonly Dictionary<string, LanguagePack> _packs;

    /// <summary>回退语言包。</summary>
    private readonly LanguagePack _fallback;

    /// <summary>找不到译文的键。</summary>
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);

    /// <summary>当前语言包。</summary>
    private LanguagePack _current;

    /// <summary>用给定的语言包创建，并切换到 <paramref name="language"/>。</summary>
    /// <param name="packs">语言包，必须包含 <see cref="FallbackLanguage"/>。</param>
    /// <param name="language">语言代码；为 null 或空时跟随系统。</param>
    public Translator(IEnumerable<LanguagePack> packs, string? language)
    {
        _packs = packs.ToDictionary(pack => pack.Code, StringComparer.OrdinalIgnoreCase);
        _fallback = _packs.TryGetValue(FallbackLanguage, out var fallback)
            ? fallback
            : throw new ArgumentException($"Missing the {FallbackLanguage} language pack", nameof(packs));
        Languages = _packs.Values.OrderBy(pack => pack.Code == FallbackLanguage ? 0 : 1).ThenBy(pack => pack.Code).ToArray();
        _current = Resolve(language);
    }

    /// <summary>当前语言改变后触发（在 <see cref="PropertyChanged"/> 之后）。</summary>
    public event EventHandler? LanguageChanged;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>可选的语言，回退语言在前。</summary>
    public IReadOnlyList<LanguagePack> Languages { get; }

    /// <summary>当前语言代码。</summary>
    public string Language => _current.Code;

    /// <summary>当前语言对应的区域性，用于格式化数字。</summary>
    public CultureInfo Culture { get; private set; } = CultureInfo.InvariantCulture;

    /// <summary>找不到译文的键（含只在回退语言中找到的键）。</summary>
    public IReadOnlyCollection<string> MissingKeys => _missing;

    /// <summary>按键取译文（供 XAML 绑定）。</summary>
    /// <param name="key">译文键，如 <c>nav.home</c>。</param>
    public string this[string key] => Get(key);

    /// <summary>读取程序内置的语言包（嵌入资源）。</summary>
    /// <param name="language">语言代码；为 null 或空时跟随系统。</param>
    public static Translator LoadBuiltIn(string? language)
    {
        var assembly = typeof(Translator).Assembly;
        var packs = new List<LanguagePack>();
        foreach (var name in assembly.GetManifestResourceNames().Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            packs.Add(LanguagePack.Load(stream));
        }

        return new Translator(packs, language);
    }

    /// <summary>按系统界面语言选择：中文系统用中文，有完全同名的语言包时用它，其他用英文。</summary>
    /// <param name="culture">系统界面语言。</param>
    /// <param name="available">可用的语言代码。</param>
    public static string ResolveSystemLanguage(CultureInfo culture, IEnumerable<string> available)
    {
        if (culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            return FallbackLanguage;
        }

        return available.FirstOrDefault(code => string.Equals(code, culture.Name, StringComparison.OrdinalIgnoreCase))
               ?? DefaultForeignLanguage;
    }

    /// <summary>把自己注册到资源字典，供 <see cref="TrExtension"/> 查找。由组合根在创建窗口前调用。</summary>
    /// <param name="resources">通常是 <see cref="Application.Resources"/>。</param>
    public void Install(ResourceDictionary resources) => resources[ResourceKey] = this;

    /// <summary>取译文；当前语言没有时回退，仍没有时返回键本身。</summary>
    /// <param name="key">译文键。</param>
    public string Get(string key)
    {
        if (_current.Strings.TryGetValue(key, out var text))
        {
            return text;
        }

        _missing.Add(key);
        return _fallback.Strings.TryGetValue(key, out var fallback) ? fallback : key;
    }

    /// <summary>取译文并按当前语言的区域性填入参数（<c>{0}</c>、<c>{1:F1}</c> 等）。</summary>
    /// <param name="key">译文键。</param>
    /// <param name="args">参数。</param>
    public string Format(string key, params object?[] args) => string.Format(Culture, Get(key), args);

    /// <summary>切换语言。语言没有变化时什么也不做。</summary>
    /// <param name="language">语言代码；为 null 或空时跟随系统。</param>
    public void SetLanguage(string? language)
    {
        var pack = Resolve(language);
        if (ReferenceEquals(pack, _current))
        {
            return;
        }

        _current = pack;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>找到语言包并更新区域性；未知的代码按跟随系统处理。</summary>
    private LanguagePack Resolve(string? language)
    {
        if (string.IsNullOrWhiteSpace(language) || !_packs.TryGetValue(language, out var pack))
        {
            var code = ResolveSystemLanguage(CultureInfo.CurrentUICulture, _packs.Keys);
            pack = _packs.GetValueOrDefault(code) ?? _fallback;
        }

        Culture = CultureInfo.GetCultureInfo(pack.Code);
        return pack;
    }
}
