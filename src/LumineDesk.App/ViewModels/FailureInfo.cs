using LumineDesk.App.Localization;
using LumineDesk.Core.Application;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 给用户看的错误说明：标题说明发生了什么，建议说明怎么办，原始信息折叠在“详细信息”中（设计 6.7）。
/// </summary>
/// <param name="Kind">失败类别。</param>
/// <param name="Title">标题。</param>
/// <param name="Advice">建议。</param>
/// <param name="Details">原始错误信息，可能为 null。</param>
public sealed record FailureInfo(SessionFailureKind Kind, string Title, string Advice, string? Details)
{
    /// <summary>按失败类别取文案。</summary>
    /// <param name="translator">翻译。</param>
    /// <param name="kind">失败类别；None 按未知错误处理。</param>
    /// <param name="details">原始错误信息。</param>
    public static FailureInfo Describe(Translator translator, SessionFailureKind kind, string? details)
    {
        if (kind == SessionFailureKind.None)
        {
            kind = SessionFailureKind.Unknown;
        }

        return new FailureInfo(kind, translator.Get($"failure.{kind}.title"), translator.Get($"failure.{kind}.advice"),
            string.IsNullOrWhiteSpace(details) ? null : details);
    }

    /// <summary>按异常归类后取文案。</summary>
    /// <param name="translator">翻译。</param>
    /// <param name="error">异常。</param>
    public static FailureInfo FromException(Translator translator, Exception error) =>
        Describe(translator, SessionFailureClassifier.Classify(error), error.Message);
}
