using LumineDesk.Platform.Windows.Guard;
using LumineDesk.Platform.Windows.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace LumineDesk.Platform.Windows.Tests.Guard;

/// <summary>人手接管、指针设置和加密。</summary>
public sealed class GuardTests : IDisposable
{
    /// <summary>临时目录。</summary>
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "lumine-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>人手操作后暂停到最后一次操作之后的设定时长。</summary>
    [Fact]
    public void UserMouseGuard_PausesAfterTrigger()
    {
        using var guard = new UserMouseGuard(0.1, NullLogger<UserMouseGuard>.Instance);
        Assert.False(guard.IsPaused);
        guard.Trigger();
        Assert.True(guard.IsPaused);
        Assert.InRange(guard.Remaining, 0.05, 0.1);
        Thread.Sleep(150);
        Assert.False(guard.IsPaused);
    }

    /// <summary>“不影响模拟操作”：时长为 0 时不安装钩子，永不暂停。</summary>
    [Fact]
    public void UserMouseGuard_DisabledWhenZero()
    {
        using var guard = new UserMouseGuard(0, NullLogger<UserMouseGuard>.Instance);
        guard.Trigger();
        Assert.False(guard.IsPaused);
        Assert.Equal(0, guard.Remaining);
    }

    /// <summary>ERROR_REQUIRES_INTERACTIVE_WINDOWSTATION：在 ssh 等非交互会话中不能修改指针设置。</summary>
    private const int RequiresInteractiveWindowStation = 1459;

    /// <summary>当前会话能否修改指针设置（写入与当前相同的值来探测，不改变系统状态）。</summary>
    private static bool CanChangePointerSettings()
    {
        try
        {
            MousePrecisionGuard.Write(MousePrecisionGuard.Read());
            return true;
        }
        catch (System.ComponentModel.Win32Exception exception) when (exception.NativeErrorCode == RequiresInteractiveWindowStation)
        {
            return false;
        }
    }

    /// <summary>应用后为线性设置，释放后还原为原值并删除备份。非交互会话中无法验证，直接返回。</summary>
    [Fact]
    public void MousePrecisionGuard_AppliesAndRestores()
    {
        if (!CanChangePointerSettings())
        {
            return;
        }

        var backup = Path.Combine(_directory, "mouse-backup.json");
        var guard = new MousePrecisionGuard(backup, NullLogger<MousePrecisionGuard>.Instance);
        var original = MousePrecisionGuard.Read();
        using (guard.Apply())
        {
            Assert.Equal(MouseSpeedSettings.Linear, MousePrecisionGuard.Read());
            Assert.True(File.Exists(backup));
        }

        Assert.Equal(original, MousePrecisionGuard.Read());
        Assert.False(File.Exists(backup));
    }

    /// <summary>上次异常退出留下的备份在启动时还原并删除；损坏的备份被丢弃。非交互会话中无法验证，直接返回。</summary>
    [Fact]
    public void MousePrecisionGuard_RestoresPendingBackup()
    {
        if (!CanChangePointerSettings())
        {
            return;
        }

        Directory.CreateDirectory(_directory);
        var backup = Path.Combine(_directory, "mouse-backup.json");
        var original = MousePrecisionGuard.Read();
        File.WriteAllText(backup, System.Text.Json.JsonSerializer.Serialize(original));
        var guard = new MousePrecisionGuard(backup, NullLogger<MousePrecisionGuard>.Instance);
        guard.RestorePendingBackup();
        Assert.False(File.Exists(backup));
        Assert.Equal(original, MousePrecisionGuard.Read());

        File.WriteAllText(backup, "{broken");
        guard.RestorePendingBackup();
        Assert.False(File.Exists(backup));
    }

    /// <summary>DPAPI 加密后能解密，密文不含明文。</summary>
    [Fact]
    public void Dpapi_RoundTrip()
    {
        var protector = new DpapiSecretProtector();
        var cipher = protector.Protect("sk-测试");
        Assert.DoesNotContain("sk-", cipher);
        Assert.Equal("sk-测试", protector.Unprotect(cipher));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
