using System.Security.Cryptography;
using System.Text;
using LumineDesk.Core.Ports;

namespace LumineDesk.Platform.Windows.Security;

/// <summary>
/// 用 DPAPI（当前 Windows 用户）加密敏感设置，换了用户或电脑后无法解密。
/// </summary>
public sealed class DpapiSecretProtector : ISecretProtector
{
    /// <summary>附加熵，避免其他程序直接解密同一用户的数据。</summary>
    private static readonly byte[] Entropy = "LumineDesk.Secret.v1"u8.ToArray();

    /// <inheritdoc />
    public string Protect(string plainText)
    {
        var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plainText), Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(data);
    }

    /// <inheritdoc />
    public string Unprotect(string protectedText)
    {
        var data = ProtectedData.Unprotect(Convert.FromBase64String(protectedText), Entropy, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(data);
    }
}
