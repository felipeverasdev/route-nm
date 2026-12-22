using System.Windows;
using System.Windows.Input;
using RouteNm.App.Services;
using RouteNm.App.ViewModels;
using RouteNm.App.Views;

namespace RouteNm.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly IUpdateService _updateService;

    public MainWindow(
        MainViewModel viewModel,
        WpfAccessibilityAnnouncer announcer,
        IUpdateService updateService)
    {
        InitializeComponent();

        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        ArgumentNullException.ThrowIfNull(announcer);

        DataContext = _viewModel;
        announcer.Attach(PoliteLiveRegion, AssertiveLiveRegion);

        _viewModel.UpdateAvailableDetected += OnUpdateAvailableDetected;

        OriginPickerControl.AirportCommitted += (_, _) => _viewModel.NotifyAirportSelected(_viewModel.OriginPicker);
        DestinationPickerControl.AirportCommitted += (_, _) => _viewModel.NotifyAirportSelected(_viewModel.DestinationPicker);

        OriginPickerControl.CalculateRequested += (_, _) => ExecuteCalculateIfReady();
        DestinationPickerControl.CalculateRequested += (_, _) => ExecuteCalculateIfReady();
    }

    private void MainWindow_OnLoaded(object sender, RoutedEventArgs e)
    {
        OriginPickerControl.FocusInput();
    }

    private void CruiseSpeedTextBox_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ExecuteCalculateIfReady();
        }
    }

    private void ExecuteCalculateIfReady()
    {
        if (_viewModel.CalculateCommand.CanExecute(null))
        {
            _viewModel.CalculateCommand.Execute(null);
        }
    }

    private void HistoryListBox_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && HistoryListBox.SelectedItem is HistoryItemViewModel item)
        {
            e.Handled = true;
            _viewModel.LoadHistoryItemCommand.Execute(item);
        }
    }

    private void HistoryListBox_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (HistoryListBox.SelectedItem is HistoryItemViewModel item)
        {
            _viewModel.LoadHistoryItemCommand.Execute(item);
        }
    }

    private void ShortcutsButton_OnClick(object sender, RoutedEventArgs e) => ShowShortcutsDialog();

    private void HelpCommand_OnExecuted(object sender, ExecutedRoutedEventArgs e) => ShowShortcutsDialog();

    private void SettingsButton_OnClick(object sender, RoutedEventArgs e) => ShowSettingsDialog();

    private void SettingsCommand_OnExecuted(object sender, ExecutedRoutedEventArgs e) => ShowSettingsDialog();

    private void CloseButton_OnClick(object sender, RoutedEventArgs e) => Close();

    private void ShowSettingsDialog()
    {
        var dialog = new SettingsWindow(_viewModel) { Owner = this };
        dialog.ShowDialog();
    }

    private void ShowShortcutsDialog()
    {
        var dialog = new ShortcutsWindow { Owner = this };
        dialog.ShowDialog();
    }

    private void OnUpdateAvailableDetected(object? sender, ReleaseUpdateInfo release)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var dialog = new UpdateWindow(release, _updateService, () => Application.Current.Shutdown())
            {
                Owner = this
            };
            dialog.ShowDialog();
        });
    }
}
