using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using LumineDesk.App.Localization;

namespace LumineDesk.App.Tests;

/// <summary>界面翻译：语言包解析、回退、格式化、跟随系统，以及内置语言包之间的一致性。</summary>
public class LocalizationTests
{
    /// <summary>嵌套对象按点号展平。</summary>
    [Fact]
    public void LanguagePackFlattensNestedStrings()
    {
        var pack = Load("""{ "code": "en-US", "name": "English", "strings": { "a": { "b": "x", "c": { "d": "y" } }, "e": "z" } }""");
        Assert.Equal("en-US", pack.Code);
        Assert.Equal("English", pack.Name);
        Assert.Equal("x", pack.Strings["a.b"]);
        Assert.Equal("y", pack.Strings["a.c.d"]);
        Assert.Equal("z", pack.Strings["e"]);
    }

    /// <summary>缺少必填字段或译文不是字符串时拒绝。</summary>
    [Theory]
    [InlineData("""{ "name": "X", "strings": {} }""")]
    [InlineData("""{ "code": "x", "strings": {} }""")]
    [InlineData("""{ "code": "x", "name": "X" }""")]
    [InlineData("""{ "code": "x", "name": "X", "strings": { "a": 1 } }""")]
    public void LanguagePackRejectsInvalidFiles(string json) => Assert.Throws<InvalidDataException>(() => Load(json));

    /// <summary>当前语言缺少的键回退到中文，再回退到键本身，并记入缺失列表。</summary>
    [Fact]
    public void MissingKeysFallBack()
    {
        var translator = Create("en-US");
        Assert.Equal("Hello", translator["greet"]);
        Assert.Equal("仅中文", translator["onlyZh"]);
        Assert.Equal("nowhere", translator["nowhere"]);
        Assert.Equal(new[] { "nowhere", "onlyZh" }, translator.MissingKeys.Order().ToArray());
    }

    /// <summary>格式化使用当前语言的区域性；切换语言时通知界面。</summary>
    [Fact]
    public void FormatAndSwitchLanguage()
    {
        var translator = Create("en-US");
        var changed = new List<string?>();
        var languageChanged = 0;
        translator.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        translator.LanguageChanged += (_, _) => languageChanged++;

        Assert.Equal("1,234 items", translator.Format("count", 1234));
        translator.SetLanguage("zh-CN");
        Assert.Equal("zh-CN", translator.Language);
        Assert.Equal("你好", translator["greet"]);
        Assert.Contains("Item[]", changed);
        Assert.Equal(1, languageChanged);

        // 语言没有变化时不通知。
        translator.SetLanguage("zh-CN");
        Assert.Equal(1, languageChanged);
    }

    /// <summary>跟随系统：中文系统用中文，其他系统用同名语言包，没有时用英文。</summary>
    [Theory]
    [InlineData("zh-TW", "zh-CN")]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("en-GB", "en-US")]
    [InlineData("ja-JP", "en-US")]
    [InlineData("en-US", "en-US")]
    public void ResolvesSystemLanguage(string culture, string expected) =>
        Assert.Equal(expected, Translator.ResolveSystemLanguage(CultureInfo.GetCultureInfo(culture), ["zh-CN", "en-US"]));

    /// <summary>内置语言包：中英文都有，键完全相同，每条译文的格式参数相同且能正常格式化。</summary>
    [Fact]
    public void BuiltInLanguagesAreComplete()
    {
        var translator = Translator.LoadBuiltIn("zh-CN");
        var codes = translator.Languages.Select(pack => pack.Code).ToArray();
        Assert.Equal(new[] { "zh-CN", "en-US" }, codes);

        var zh = translator.Languages[0].Strings;
        var en = translator.Languages[1].Strings;
        Assert.Empty(zh.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(zh.Keys));
        foreach (var (key, text) in zh)
        {
            Assert.True(Placeholders(text).SequenceEqual(Placeholders(en[key])), $"Placeholders differ: {key}");
            var args = Enumerable.Repeat<object>(1.5, Placeholders(text).DefaultIfEmpty(-1).Max() + 1).ToArray();
            _ = string.Format(CultureInfo.InvariantCulture, text, args);
            _ = string.Format(CultureInfo.InvariantCulture, en[key], args);
        }
    }

    /// <summary>译文中的格式参数序号。</summary>
    private static int[] Placeholders(string text) =>
        Regex.Matches(text, @"\{(\d+)").Select(match => int.Parse(match.Groups[1].Value)).Distinct().Order().ToArray();

    /// <summary>用两个小语言包创建翻译。</summary>
    private static Translator Create(string language) => new(
        [
            Load("""{ "code": "zh-CN", "name": "中文", "strings": { "greet": "你好", "onlyZh": "仅中文", "count": "{0:N0} 项" } }"""),
            Load("""{ "code": "en-US", "name": "English", "strings": { "greet": "Hello", "count": "{0:N0} items" } }"""),
        ],
        language);

    /// <summary>从字符串读取语言包。</summary>
    private static LanguagePack Load(string json) => LanguagePack.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));
}
