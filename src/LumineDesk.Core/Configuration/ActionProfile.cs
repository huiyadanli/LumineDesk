using LumineDesk.Core.Protocol;

namespace LumineDesk.Core.Configuration;

/// <summary>
/// 解析游戏的按键语义表（原版 <c>action_profile</c>）。
/// </summary>
public static class ActionProfile
{
    /// <summary>
    /// 把“协议按键名 → 语义名”解析为“规范按键名 → 语义”。
    /// 语义名使用原版的小写下划线写法：continuous / pulse / model_timed / relative_motion / unknown。
    /// </summary>
    /// <exception cref="ArgumentException">按键名或语义不合法、重复，或把鼠标键设为持续语义。</exception>
    public static IReadOnlyDictionary<string, ActionKind> Parse(IReadOnlyDictionary<string, string>? raw)
    {
        var result = new Dictionary<string, ActionKind>(StringComparer.Ordinal);
        if (raw is null)
        {
            return result;
        }

        foreach (var (name, semantic) in raw)
        {
            if (!KeyNames.TryCanonical(name, out var key))
            {
                throw new ArgumentException($"Unsupported action key: '{name}'");
            }

            var kind = ParseKind(semantic);
            if (result.ContainsKey(key))
            {
                throw new ArgumentException($"duplicate control '{key}'");
            }

            if (kind == ActionKind.Continuous && KeyNames.MouseButtons.Contains(key))
            {
                throw new ArgumentException("mouse buttons cannot be continued");
            }

            result[key] = kind;
        }

        return result;
    }

    /// <summary>解析语义名。</summary>
    private static ActionKind ParseKind(string semantic) => semantic switch
    {
        "continuous" => ActionKind.Continuous,
        "pulse" => ActionKind.Pulse,
        "model_timed" => ActionKind.ModelTimed,
        "relative_motion" => ActionKind.RelativeMotion,
        "unknown" => ActionKind.Unknown,
        _ => throw new ArgumentException($"'{semantic}' is not a valid ActionKind"),
    };
}
