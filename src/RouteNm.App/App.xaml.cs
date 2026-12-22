using System.Windows;
using RouteNm.App.Services;
using RouteNm.App.ViewModels;
using RouteNm.Core.Services;

namespace RouteNm.App;

public partial class App : Application
{
    private WpfThemeService? _themeService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var announcer = new WpfAccessibilityAnnouncer();
        var clipboard = new WpfClipboardService();
        _themeService = new WpfThemeService();
        var settings = new JsonSettingsService();
        var calculator = new GreatCircleCalculator();

        var viewModel = new MainViewModel(
            calculator,
            announcer,
            clipboard,
            _themeService,
            settings);

        var mainWindow = new MainWindow(viewModel, announcer);
        MainWindow = mainWindow;
        mainWindow.Show();

        _ = viewModel.InitializeAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _themeService?.Dispose();
        base.OnExit(e);
    }
}
