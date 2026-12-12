namespace LumineDesk.Core.Ports;

/// <summary>
/// 加密保存敏感设置（Platform 用 DPAPI 实现），如模型服务的 API Key。
/// </summary>
public interface ISecretProtector
{
    /// <summary>加密为可保存的文本。</summary>
    string Protect(string plainText);

    /// <summary>解密。</summary>
    /// <exception cref="System.Security.Cryptography.CryptographicException">无法解密（如换了 Windows 用户）。</exception>
    string Unprotect(string protectedText);
}
