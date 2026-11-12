using System.Windows;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using YhLibrary.Payments.TestTool.Pages;

namespace YhLibrary.Payments.TestTool;

public partial class MainWindow : FluentWindow
{
    private readonly CachedPageProvider _pages = new();

    public MainWindow()
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);

        // 페이지를 캐시해서 탭을 오가도 시뮬레이터·연결 상태가 유지되게 한다.
        RootNavigation.SetPageProviderService(_pages);
        Loaded += (_, _) => RootNavigation.Navigate(typeof(PaymentPage));
        Closed += async (_, _) => await _pages.DisposeAllAsync();
    }

    private void OnToggleTheme(object sender, RoutedEventArgs e)
    {
        var next = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark ? ApplicationTheme.Light : ApplicationTheme.Dark;
        ApplicationThemeManager.Apply(next, WindowBackdropType.Mica, updateAccent: true);
    }

    private sealed class CachedPageProvider : INavigationViewPageProvider
    {
        private readonly Dictionary<Type, object> _cache = [];

        public object? GetPage(Type pageType)
        {
            if (!_cache.TryGetValue(pageType, out var page))
            {
                page = Activator.CreateInstance(pageType)!;
                _cache[pageType] = page;
            }

            return page;
        }

        public async Task DisposeAllAsync()
        {
            foreach (var page in _cache.Values.OfType<IAsyncDisposable>())
            {
                await page.DisposeAsync();
            }
        }
    }
}
