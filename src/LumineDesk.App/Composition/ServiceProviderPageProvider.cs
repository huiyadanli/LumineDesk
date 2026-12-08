using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Abstractions;

namespace LumineDesk.App.Composition;

/// <summary>
/// 导航页面提供者：主窗口左侧菜单切换页面时，从容器中取出页面实例（页面注册为单例，切换后保留输入和滚动位置）。
/// </summary>
/// <param name="services">服务容器。</param>
public sealed class ServiceProviderPageProvider(IServiceProvider services) : INavigationViewPageProvider
{
    /// <inheritdoc />
    public object? GetPage(Type pageType) => services.GetRequiredService(pageType);
}
