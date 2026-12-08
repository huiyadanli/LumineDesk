using LumineDesk.Core.Protocol;
using LumineDesk.Platform.Windows.Input;

namespace LumineDesk.Platform.Windows.Tests.Input;

/// <summary>扫描码表。不发送真实输入。</summary>
public class ScanCodeInputTests
{
    /// <summary>协议中的每个规范按键名都能发送（否则模型输出的按键会在运行时报错）。</summary>
    [Fact]
    public void EveryProtocolKeyIsMapped()
    {
        var missing = KeyNames.CanonicalNames.Where(key => !ScanCodeInput.IsKnown(key)).ToList();
        Assert.Empty(missing);
    }

    /// <summary>未知按键名不认识，大小写不敏感。</summary>
    [Fact]
    public void UnknownKeysAreRejected()
    {
        Assert.False(ScanCodeInput.IsKnown("foo"));
        Assert.True(ScanCodeInput.IsKnown("W"));
        Assert.False(ScanCodeInput.IsKnown("lmb"));
        Assert.False(new ScanCodeInput().SetKey("foo", true));
    }
}
