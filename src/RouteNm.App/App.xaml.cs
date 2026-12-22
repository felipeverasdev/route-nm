using System.Windows;
using RouteNm.App.Services;
using RouteNm.App.ViewModels;
using RouteNm.Core.Services;

namespace RouteNm.App;

public partial class App : Application
{
    private WpfThemeService? _themeService;
    private GitHubUpdateService? _updateService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var announcer = new WpfAccessibilityAnnouncer();
        var clipboard = new WpfClipboardService();
        _themeService = new WpfThemeService();
        var settings = new JsonSettingsService();
        var calculator = new GreatCircleCalculator();
        _updateService = new GitHubUpdateService();

        var viewModel = new MainViewModel(
            calculator,
            announcer,
            clipboard,
            _themeService,
            settings,
            updateService: _updateService);

        var mainWindow = new MainWindow(viewModel, announcer, _updateService);
        MainWindow = mainWindow;
        mainWindow.Show();

        _ = InitializeAndCheckUpdatesAsync(viewModel);
    }

    private static async Task InitializeAndCheckUpdatesAsync(MainViewModel viewModel)
    {
        await viewModel.InitializeAsync();
        await viewModel.CheckForUpdatesOnStartupAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _updateService?.Dispose();
        _themeService?.Dispose();
        base.OnExit(e);
    }
}
