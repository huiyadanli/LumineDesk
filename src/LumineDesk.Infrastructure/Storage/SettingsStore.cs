using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using Microsoft.Extensions.Logging;

namespace LumineDesk.Infrastructure.Storage;

/// <summary>
/// 设置的读写：snake_case JSON，原子写入，API Key 加密保存。防抖由调用方（界面层）负责。
/// </summary>
public sealed class SettingsStore
{
    /// <summary>加密后的 API Key 前缀。</summary>
    private const string ProtectedPrefix = "protected:";

    /// <summary>序列化选项。</summary>
    public static JsonSerializerOptions SerializerOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = null,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>调试选项在设置文件中的属性名（不保存）。</summary>
    private static readonly string DebugPropertyName = JsonNamingPolicy.SnakeCaseLower.ConvertName(nameof(AppSettings.Debug));

    /// <summary>设置文件路径。</summary>
    private readonly string _path;

    /// <summary>加密器。</summary>
    private readonly ISecretProtector _protector;

    /// <summary>日志。</summary>
    private readonly ILogger _logger;

    /// <summary>创建存储。</summary>
    public SettingsStore(string path, ISecretProtector protector, ILogger<SettingsStore> logger)
    {
        _path = path;
        _protector = protector;
        _logger = logger;
    }

    /// <summary>读取设置；文件不存在时返回默认值。</summary>
    /// <exception cref="JsonException">文件内容不是合法的设置。</exception>
    public AppSettings Load()
    {
        if (!File.Exists(_path))
        {
            return new AppSettings();
        }

        var node = JsonNode.Parse(File.ReadAllText(_path),
                       documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
                   ?? throw new JsonException($"{_path} is empty");
        var settings = node.Deserialize<AppSettings>(SerializerOptions) ?? new AppSettings();

        // 调试选项只在本次运行有效：旧版本保存过的值也不读取，启动时全部关闭。
        settings.Debug = new DebugSettings();
        var apiKey = settings.ModelServer.ApiKey;
        if (apiKey is not null && apiKey.StartsWith(ProtectedPrefix, StringComparison.Ordinal))
        {
            try
            {
                settings.ModelServer.ApiKey = _protector.Unprotect(apiKey[ProtectedPrefix.Length..]);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Cannot decrypt the saved API key; please enter it again.");
                settings.ModelServer.ApiKey = null;
            }
        }

        return settings;
    }

    /// <summary>原子保存设置，API Key 加密后写入；调试选项不写入。</summary>
    public void Save(AppSettings settings)
    {
        var node = JsonSerializer.SerializeToNode(settings, SerializerOptions)!.AsObject();
        node.Remove(DebugPropertyName);
        if (!string.IsNullOrEmpty(settings.ModelServer.ApiKey))
        {
            node["model_server"]!["api_key"] = ProtectedPrefix + _protector.Protect(settings.ModelServer.ApiKey);
        }

        AtomicFile.WriteAllText(_path, node.ToJsonString(SerializerOptions));
    }
}
