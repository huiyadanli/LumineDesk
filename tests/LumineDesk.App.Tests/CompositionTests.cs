using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows.Threading;
using LumineDesk.App.Composition;
using System.Text.Json.Nodes;
using LumineDesk.App.Localization;
using LumineDesk.App.Logging;
using LumineDesk.App.Overlay;
using LumineDesk.App.Services;
using LumineDesk.App.ViewModels;
using LumineDesk.App.Views;
using LumineDesk.Core.Configuration;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Protocol;
using LumineDesk.Core.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LumineDesk.App.Tests;

/// <summary>
/// 在 STA 线程上加载 App 资源、解析组合根并实例化主窗口（不显示），检查 XAML 和依赖注册；再走一遍 ViewModel 的基本流程。
/// 一个进程只能有一个 WPF Application，所以全部放在一个测试里。
/// </summary>
public class CompositionTests
{
    /// <summary>组合根、XAML 和 ViewModel。</summary>
    [Fact]
    public void CompositionRootViewsAndViewModels()
    {
        var root = Path.Combine(Path.GetTempPath(), "lumine-app-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(Path.Combine(AppContext.BaseDirectory, "prompts"), Path.Combine(root, "prompts"));
            RunOnSta(() => Exercise(new AppPaths(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>测试主体。</summary>
    private static void Exercise(AppPaths paths)
    {
        var app = new App();
        app.InitializeComponent();

        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        services.AddLumineDesk(paths, new UiLogBuffer());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        // 0. 界面翻译：与 App.OnStartup 相同，在创建窗口前放进应用资源；固定为中文，与系统语言无关。
        var translator = provider.GetRequiredService<Translator>();
        translator.SetLanguage("zh-CN");
        translator.Install(app.Resources);

        // 1. 主窗口和左侧菜单的各个页面的 XAML 都能加载，页面提供者从容器中取出页面。
        var window = provider.GetRequiredService<MainWindow>();
        Assert.IsType<MainWindowViewModel>(window.DataContext);
        provider.GetRequiredService<ProcessSafety>();
        var pages = provider.GetRequiredService<ServiceProviderPageProvider>();
        foreach (var pageType in new[]
                 {
                     typeof(HomePage), typeof(RecordsPage), typeof(PerformancePage), typeof(PromptsPage), typeof(LogPage),
                     typeof(SettingsPage),
                 })
        {
            var page = Assert.IsAssignableFrom<System.Windows.Controls.Page>(pages.GetPage(pageType));
            Assert.NotNull(page.DataContext);
        }

        // 2. 运行页：游戏列表来自内置提示词，指令带出游戏配置中的默认值。
        var run = provider.GetRequiredService<RunViewModel>();
        Assert.Contains("genshin_impact_cn", run.Games);
        run.SelectedGame = "genshin_impact_cn";
        Assert.Equal("推进游戏主线剧情，逐步探索和解锁地图", run.Instruction);
        Assert.False(run.StartCommand.CanExecute(null) && run.SelectedWindow is null);
        Assert.False(string.IsNullOrEmpty(run.WindowHint));
        Assert.Equal("准备就绪", run.StateText);
        Assert.Equal(3, run.CaptureModes.Count);
        Assert.DoesNotContain(run.CaptureModes, option => option.Value == CaptureMode.WgcHdr);

        // 3. 提示词页：修改后不能切换游戏；保存为覆盖；恢复默认。
        var prompts = provider.GetRequiredService<PromptsViewModel>();
        prompts.SelectedGame = "genshin_impact_cn";
        var original = prompts.Text;
        Assert.Contains("推进游戏主线剧情", prompts.PreviewText);
        prompts.Text = original + "\n附加规则";
        Assert.True(prompts.IsDirty);
        Assert.False(prompts.CanSwitchGame);
        prompts.SaveCommand.Execute(null);
        Assert.True(prompts.IsCustomized);
        Assert.True(File.Exists(Path.Combine(paths.UserPrompts, "games", "genshin_impact_cn.txt")));
        prompts.RestoreDefaultCommand.Execute(null);
        Assert.False(prompts.IsCustomized);
        Assert.Equal(original, prompts.Text);

        // 4. 新建游戏会通知运行页。
        prompts.NewGameName = "my_game_en";
        prompts.NewGameCommand.Execute(null);
        Assert.Contains("my_game_en", run.Games);
        Assert.Equal("my_game_en", run.SelectedGame);
        prompts.RestoreDefaultCommand.Execute(null);
        Assert.DoesNotContain("my_game_en", run.Games);

        // 5. 设置页：修改写入当前设置；会话快照是深拷贝；无效分辨率不写入。
        var settingsPage = provider.GetRequiredService<SettingsViewModel>();
        var settings = provider.GetRequiredService<SettingsService>();
        settingsPage.MaxExtensionMs = 999;
        Assert.Equal(ContinuitySettings.MaxExtensionLimitMs, settings.Current.ActionContinuity.MaxExtensionMs);
        run.CaptureMode = CaptureMode.BitBlt;
        settingsPage.FrameSize = "abc";
        Assert.NotNull(settingsPage.FrameSizeError);
        Assert.Equal(FrameSize.DefaultSpec, settings.Current.Capture.FrameSize);
        settingsPage.ApiKey = "secret";
        var snapshot = settings.Snapshot();
        Assert.NotSame(settings.Current.ModelServer, snapshot.ModelServer);
        Assert.Equal(CaptureMode.BitBlt, snapshot.Capture.Mode);
        Assert.Equal("secret", snapshot.ModelServer.ApiKey);

        // 6. 保存后 API Key 加密，重新读取后还原。
        settings.Flush();
        var saved = File.ReadAllText(paths.SettingsFile);
        Assert.DoesNotContain("secret", saved);
        var reloaded = new SettingsService(provider.GetRequiredService<Infrastructure.Storage.SettingsStore>(),
            provider.GetRequiredService<ILogger<SettingsService>>(), paths);
        Assert.Equal("secret", reloaded.Current.ModelServer.ApiKey);
        Assert.Equal(CaptureMode.BitBlt, reloaded.Current.Capture.Mode);

        // 7. 遮罩：XAML 能加载，快照能映射到显示数据；详细档位有折线图。
        var hub = provider.GetRequiredService<TelemetryHub>();
        hub.OnSessionStarted(new SessionInfo("genshin_impact_cn", "go", ModelMode.Reasoning, "http://x", 32768, 60, 4, 10, null));
        hub.OnStatus(new AgentStatus(AgentState.Running));
        hub.OnActionStarted(3, [new ActionSlice(10, 0, 0, ["w"]), new ActionSlice(0, 0, 0, ["w", "shift"])]);
        foreach (var index in new[] { 0, 1, 2 })
        {
            hub.OnRecord(new JsonObject
            {
                ["observation_index"] = index,
                ["inference_status"] = index == 2 ? "error" : "completed",
                ["action_status"] = index == 2 ? "inference_error" : "executed",
                ["inference_latency_ms"] = 150.0 + index * 100,
                ["observation_captured_at_unix"] = 100.0,
                ["action_started_at_unix"] = 100.25 + index * 0.1,
                ["reasoning_emitted"] = index == 1,
                ["thought"] = index == 1 ? "先去传送点" : string.Empty,
                ["error"] = index == 2 ? "timeout" : null,
            });
        }

        var overlay = provider.GetRequiredService<OverlayController>().ViewModel;
        var overlaySettings = new OverlaySettings { Mode = OverlayMode.Detailed, Opacity = 0.5 };
        overlay.Apply(hub.Snapshot(), overlaySettings, 1_700_000_000, 1000);
        Assert.True(overlay.IsDetailed);
        Assert.Equal("先去传送点", overlay.ThoughtText);
        Assert.Equal(2, overlay.SliceCells.Count);
        Assert.Equal("W +鼠标", overlay.SliceCells[0]);
        Assert.Equal(2, overlay.Sparkline.Count);
        // 第 1 步思考；第 2 步推理出错，不计入间隔。
        Assert.Equal("距上次思考 0 步 · 约 10 步后强制思考", overlay.ThinkingText);
        Assert.Equal(128, ((System.Windows.Media.SolidColorBrush)overlay.Background).Color.A);
        var overlayWindow = new OverlayWindow { DataContext = overlay };
        overlayWindow.EnsureHandle();
        Assert.NotEqual(0, overlayWindow.Handle);
        overlayWindow.Close();

        // 8. 性能统计：关键指标、各阶段耗时和暂停统计来自快照。
        var performance = provider.GetRequiredService<PerformanceViewModel>();
        performance.Poll();
        Assert.NotEqual("—", performance.InferenceText);
        Assert.NotEqual("—", performance.Metrics.Single(row => row.Metric == TelemetryMetric.Inference).Last);

        // 9. 日志：增量读取，可只看警告和错误。
        var buffer = provider.GetRequiredService<UiLogBuffer>();
        buffer.Add(DateTime.Now, "INF", "started");
        buffer.Add(DateTime.Now, "WRN", "slow");
        var log = provider.GetRequiredService<LogViewModel>();
        log.Poll();
        Assert.Equal(2, log.Lines.Count);
        log.WarningsOnly = true;
        Assert.Equal("slow", Assert.Single(log.View.Cast<LogLine>()).Message);

        // 10. 运行记录：增量读取、按状态筛选、按文本搜索；新会话清空。
        var details = provider.GetRequiredService<DetailsViewModel>();
        details.Poll();
        Assert.Equal(3, details.Rows.Count);
        Assert.True(details.HasRows);
        details.Filter = details.Filters.Single(option => option.Value == "error");
        Assert.Single(details.View.Cast<StepRowItem>());
        details.Filter = details.Filters[0];
        details.Search = "传送";
        Assert.Equal(1, Assert.Single(details.View.Cast<StepRowItem>()).Index);
        details.Search = string.Empty;
        hub.OnSessionStarted(new SessionInfo("g", "i", ModelMode.Instant, "u", null, null, null, 0, null));
        details.Poll();
        Assert.Empty(details.Rows);
        Assert.False(details.HasRows);

        // 11. 切换为英文：设置页修改语言后立即生效，选项、统计和遮罩的文字都换成英文；全程没有缺失的译文。
        Assert.Equal(OverlayDock.BottomLeft, new OverlaySettings().Dock);
        settingsPage.Language = "en-US";
        Assert.Equal("en-US", translator.Language);
        Assert.Equal("en-US", settings.Current.Language);
        Assert.Equal("All", details.Filters[0].Label);
        Assert.Equal("End to end", performance.Metrics.Single(row => row.Metric == TelemetryMetric.EndToEnd).Name);
        Assert.Equal("Use system setting", settingsPage.Languages[0].Label);
        overlay.Apply(hub.Snapshot(), overlaySettings, 1_700_000_000, 1000);
        Assert.Equal("(no reasoning yet)", overlay.ThoughtText);
        Assert.Empty(translator.MissingKeys);
        settingsPage.Language = string.Empty;
        Assert.Null(settings.Current.Language);

        window.Close();
        Dispatcher.CurrentDispatcher.InvokeShutdown();
    }

    /// <summary>在 STA 线程上运行并传回异常。</summary>
    private static void RunOnSta(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    /// <summary>复制目录。</summary>
    private static void CopyDirectory(string source, string target)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }
}
