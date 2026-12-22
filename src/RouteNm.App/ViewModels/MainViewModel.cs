using System.Collections.ObjectModel;
using System.Globalization;
using RouteNm.App.Services;
using RouteNm.Core.Models;
using RouteNm.Core.Services;

namespace RouteNm.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private static readonly int[] FontScaleSteps = [100, 115, 130, 150, 175];
    private const int MaxHistoryItems = 50;

    private readonly IGreatCircleCalculator _calculator;
    private readonly IAccessibilityAnnouncer _announcer;
    private readonly IClipboardService _clipboard;
    private readonly IThemeService _themeService;
    private readonly ISettingsService _settingsService;
    private readonly IUpdateService? _updateService;

    private IAirportCatalog? _catalog;
    private string _cruiseSpeedText = string.Empty;
    private RouteCalculationResult? _currentResult;
    private string _errorMessage = string.Empty;
    private string _statusAnnouncementPreview = string.Empty;
    private string _airportCountText = "Loading offline airport catalog...";
    private bool _isCatalogReady;
    private AppThemePreference _selectedTheme;
    private int _fontScalePercent;
    private bool _alwaysOnTop;
    private bool _spellIcaoAloud;
    private bool _autoCheckUpdates;
    private bool _isHighContrastActive;
    private string _copyButtonText = "Copy _Result";
    private string _updateStatusMessage = "Automatic update checks are enabled.";

    public MainViewModel(
        IGreatCircleCalculator calculator,
        IAccessibilityAnnouncer announcer,
        IClipboardService clipboard,
        IThemeService themeService,
        ISettingsService settingsService,
        IAirportCatalog? initialCatalog = null,
        IUpdateService? updateService = null)
    {
        _calculator = calculator ?? throw new ArgumentNullException(nameof(calculator));
        _announcer = announcer ?? throw new ArgumentNullException(nameof(announcer));
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _updateService = updateService;

        var settings = _settingsService.Load();
        _selectedTheme = settings.ThemePreference;
        _fontScalePercent = NormalizeFontScale(settings.FontScalePercent);
        _alwaysOnTop = settings.AlwaysOnTop;
        _spellIcaoAloud = settings.SpellIcaoAloud;
        _autoCheckUpdates = settings.AutoCheckUpdates;
        _isHighContrastActive = _themeService.IsHighContrastActive;

        _themeService.HighContrastChanged += (_, _) =>
        {
            IsHighContrastActive = _themeService.IsHighContrastActive;
        };

        OriginPicker = new AirportPickerViewModel("Origin", _spellIcaoAloud);
        DestinationPicker = new AirportPickerViewModel("Destination", _spellIcaoAloud);

        CalculateCommand = new RelayCommand(Calculate, () => IsCatalogReady);
        SwapCommand = new RelayCommand(SwapAirports);
        CopyResultCommand = new RelayCommand(CopyResult, () => HasResult);
        ClearCommand = new RelayCommand(ClearInputs);
        LoadHistoryItemCommand = new RelayCommand(p =>
        {
            if (p is HistoryItemViewModel item)
            {
                LoadHistoryItem(item);
            }
        });
        ClearHistoryCommand = new RelayCommand(ClearHistory, () => History.Count > 0);
        IncreaseFontScaleCommand = new RelayCommand(IncreaseFontScale, () => FontScalePercent < FontScaleSteps[^1]);
        DecreaseFontScaleCommand = new RelayCommand(DecreaseFontScale, () => FontScalePercent > FontScaleSteps[0]);
        ResetFontScaleCommand = new RelayCommand(ResetFontScale, () => FontScalePercent != 100);
        ToggleAlwaysOnTopCommand = new RelayCommand(() => AlwaysOnTop = !AlwaysOnTop);

        ApplyVisualPreferences();

        if (initialCatalog is not null)
        {
            AttachCatalog(initialCatalog);
        }
    }

    public AirportPickerViewModel OriginPicker { get; }
    public AirportPickerViewModel DestinationPicker { get; }
    public ObservableCollection<HistoryItemViewModel> History { get; } = [];

    public IReadOnlyList<AppThemePreference> ThemeOptions { get; } =
        [AppThemePreference.System, AppThemePreference.Light, AppThemePreference.Dark];

    public IReadOnlyList<int> FontScaleOptions { get; } = FontScaleSteps;

    public RelayCommand CalculateCommand { get; }
    public RelayCommand SwapCommand { get; }
    public RelayCommand CopyResultCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand LoadHistoryItemCommand { get; }
    public RelayCommand ClearHistoryCommand { get; }
    public RelayCommand IncreaseFontScaleCommand { get; }
    public RelayCommand DecreaseFontScaleCommand { get; }
    public RelayCommand ResetFontScaleCommand { get; }
    public RelayCommand ToggleAlwaysOnTopCommand { get; }

    public string CruiseSpeedText
    {
        get => _cruiseSpeedText;
        set => SetProperty(ref _cruiseSpeedText, value);
    }

    public RouteCalculationResult? CurrentResult
    {
        get => _currentResult;
        private set
        {
            if (SetProperty(ref _currentResult, value))
            {
                OnPropertyChanged(nameof(HasResult));
                OnPropertyChanged(nameof(HasNoResult));
                OnPropertyChanged(nameof(PrimaryDistanceText));
                OnPropertyChanged(nameof(BearingText));
                OnPropertyChanged(nameof(KmConversionText));
                OnPropertyChanged(nameof(SmConversionText));
                OnPropertyChanged(nameof(EteText));
                OnPropertyChanged(nameof(HasEte));
                OnPropertyChanged(nameof(RouteHeaderText));
                CopyButtonText = "Copy _Result";
                CopyResultCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasResult => _currentResult is not null;

    public bool HasNoResult => _currentResult is null;

    public bool HasEmptyHistory => History.Count == 0;

    public string CopyButtonText
    {
        get => _copyButtonText;
        private set => SetProperty(ref _copyButtonText, value);
    }

    public string CurrentVersionDisplay =>
        $"v{(_updateService?.CurrentVersion ?? typeof(MainViewModel).Assembly.GetName().Version)?.ToString(3) ?? "1.0.0"}";

    public event EventHandler<ReleaseUpdateInfo>? UpdateAvailableDetected;

    public string UpdateStatusMessage
    {
        get => _updateStatusMessage;
        private set => SetProperty(ref _updateStatusMessage, value);
    }

    public bool AutoCheckUpdates
    {
        get => _autoCheckUpdates;
        set
        {
            if (SetProperty(ref _autoCheckUpdates, value))
            {
                SaveSettings();
                AnnounceStatus(value
                    ? "Automatic update checks enabled."
                    : "Automatic update checks disabled.");
            }
        }
    }

    public async Task CheckForUpdatesOnStartupAsync()
    {
        if (!AutoCheckUpdates || _updateService is null)
        {
            return;
        }

        try
        {
            var result = await _updateService.CheckForUpdateAsync();
            if (result.IsUpdateAvailable && result.LatestRelease is not null)
            {
                UpdateStatusMessage = $"Update v{result.LatestRelease.Version.ToString(3)} is available.";
                UpdateAvailableDetected?.Invoke(this, result.LatestRelease);
            }
        }
        catch
        {
            // Startup update checks must never interrupt offline usage.
        }
    }

    public async Task CheckForUpdatesManualAsync()
    {
        if (_updateService is null)
        {
            UpdateStatusMessage = $"RouteNM {CurrentVersionDisplay} is up to date.";
            AnnounceStatus(UpdateStatusMessage);
            return;
        }

        UpdateStatusMessage = "Checking for updates...";
        var result = await _updateService.CheckForUpdateAsync();

        if (result.IsUpdateAvailable && result.LatestRelease is not null)
        {
            UpdateStatusMessage = $"Update v{result.LatestRelease.Version.ToString(3)} is available.";
            AnnounceStatus(UpdateStatusMessage);
            UpdateAvailableDetected?.Invoke(this, result.LatestRelease);
        }
        else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            UpdateStatusMessage = $"Could not check for updates: {result.ErrorMessage}";
            AnnounceStatus(UpdateStatusMessage);
        }
        else
        {
            UpdateStatusMessage = $"RouteNM {CurrentVersionDisplay} is up to date.";
            AnnounceStatus(UpdateStatusMessage);
        }
    }

    public string RouteHeaderText =>
        _currentResult is null
            ? string.Empty
            : $"{_currentResult.Origin.DisplayCode}  →  {_currentResult.Destination.DisplayCode}";

    public string PrimaryDistanceText =>
        _currentResult is null
            ? "—"
            : string.Create(CultureInfo.InvariantCulture, $"{_currentResult.DistanceNm:N1} NM");

    public string BearingText =>
        _currentResult is null
            ? "—"
            : $"{_currentResult.FormattedInitialBearing} True";

    public string KmConversionText =>
        _currentResult is null
            ? "—"
            : string.Create(CultureInfo.InvariantCulture, $"{_currentResult.DistanceKm:N1} km");

    public string SmConversionText =>
        _currentResult is null
            ? "—"
            : string.Create(CultureInfo.InvariantCulture, $"{_currentResult.DistanceSm:N1} sm");

    public bool HasEte => _currentResult?.EstimatedTimeEnroute is not null;

    public string EteText =>
        _currentResult?.EstimatedTimeEnroute is { } ete && _currentResult.GroundSpeedKnots is { } kt
            ? string.Create(CultureInfo.InvariantCulture, $"{RouteResultFormatter.FormatEte(ete)} (@ {kt:N0} kt)")
            : "Optional — enter cruise speed in kt";

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(_errorMessage);

    public string StatusAnnouncementPreview
    {
        get => _statusAnnouncementPreview;
        private set => SetProperty(ref _statusAnnouncementPreview, value);
    }

    public string AirportCountText
    {
        get => _airportCountText;
        private set => SetProperty(ref _airportCountText, value);
    }

    public bool IsCatalogReady
    {
        get => _isCatalogReady;
        private set
        {
            if (SetProperty(ref _isCatalogReady, value))
            {
                CalculateCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public AppThemePreference SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (SetProperty(ref _selectedTheme, value))
            {
                _themeService.ApplyTheme(value);
                SaveSettings();
                AnnounceStatus($"Theme set to {value}.");
            }
        }
    }

    public int FontScalePercent
    {
        get => _fontScalePercent;
        set
        {
            var normalized = NormalizeFontScale(value);
            if (SetProperty(ref _fontScalePercent, normalized))
            {
                _themeService.ApplyFontScale(normalized);
                SaveSettings();
                IncreaseFontScaleCommand.RaiseCanExecuteChanged();
                DecreaseFontScaleCommand.RaiseCanExecuteChanged();
                ResetFontScaleCommand.RaiseCanExecuteChanged();
                AnnounceStatus($"Text size set to {normalized} percent.");
            }
        }
    }

    public bool AlwaysOnTop
    {
        get => _alwaysOnTop;
        set
        {
            if (SetProperty(ref _alwaysOnTop, value))
            {
                SaveSettings();
                AnnounceStatus(value ? "Always on top enabled." : "Always on top disabled.");
            }
        }
    }

    public bool SpellIcaoAloud
    {
        get => _spellIcaoAloud;
        set
        {
            if (SetProperty(ref _spellIcaoAloud, value))
            {
                OriginPicker.UpdateSpellIcao(value);
                DestinationPicker.UpdateSpellIcao(value);
                foreach (var item in History)
                {
                    item.UpdateSpellIcao(value);
                }

                SaveSettings();
                AnnounceStatus(value
                    ? "Screen reader will spell ICAO codes aloud."
                    : "Screen reader will read ICAO codes normally.");
            }
        }
    }

    public bool IsHighContrastActive
    {
        get => _isHighContrastActive;
        private set
        {
            if (SetProperty(ref _isHighContrastActive, value))
            {
                OnPropertyChanged(nameof(CanSelectTheme));
            }
        }
    }

    public bool CanSelectTheme => !IsHighContrastActive;

    public async Task InitializeAsync()
    {
        if (IsCatalogReady)
        {
            return;
        }

        var catalog = await Task.Run(AirportCatalog.LoadEmbedded);
        AttachCatalog(catalog);
    }

    public void AttachCatalog(IAirportCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        OriginPicker.AttachCatalog(_catalog);
        DestinationPicker.AttachCatalog(_catalog);
        AirportCountText = string.Create(CultureInfo.InvariantCulture, $"{_catalog.Count:N0} airports loaded offline");
        IsCatalogReady = true;
    }

    public void NotifyAirportSelected(AirportPickerViewModel picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        ClearError();
        AnnounceStatus(picker.StatusAccessibleText);
    }

    private void Calculate()
    {
        ClearError();

        if (!IsCatalogReady)
        {
            ReportError("Airport catalog is still loading. Please wait a moment.");
            return;
        }

        if (!OriginPicker.TryResolveCurrentText())
        {
            ReportError("Please select a valid origin airport from the suggestions or enter an exact ICAO or IATA code.");
            return;
        }

        if (!DestinationPicker.TryResolveCurrentText())
        {
            ReportError("Please select a valid destination airport from the suggestions or enter an exact ICAO or IATA code.");
            return;
        }

        double? speedKnots = null;
        if (!string.IsNullOrWhiteSpace(CruiseSpeedText))
        {
            if (!TryParseSpeed(CruiseSpeedText, out var parsedSpeed))
            {
                ReportError("Cruise speed must be a number between 1 and 5,000 knots.");
                return;
            }

            speedKnots = parsedSpeed;
        }

        try
        {
            var result = _calculator.Calculate(OriginPicker.SelectedAirport!, DestinationPicker.SelectedAirport!, speedKnots);
            CurrentResult = result;
            AddToHistory(result);
            AnnounceStatus(RouteResultFormatter.FormatCalculationAnnouncement(result, SpellIcaoAloud));
        }
        catch (ArgumentException ex)
        {
            ReportError(ex.Message);
        }
    }

    private void SwapAirports()
    {
        ClearError();

        var origAirport = OriginPicker.SelectedAirport;
        var origQuery = OriginPicker.QueryText;
        var destAirport = DestinationPicker.SelectedAirport;
        var destQuery = DestinationPicker.QueryText;

        OriginPicker.SetAirport(destAirport, destQuery);
        DestinationPicker.SetAirport(origAirport, origQuery);

        if (CurrentResult is not null && OriginPicker.HasSelectedAirport && DestinationPicker.HasSelectedAirport)
        {
            Calculate();
            return;
        }

        AnnounceStatus("Origin and destination swapped.");
    }

    private void CopyResult()
    {
        if (CurrentResult is null)
        {
            return;
        }

        var text = RouteResultFormatter.FormatClipboardText(CurrentResult);
        if (_clipboard.TrySetText(text))
        {
            CopyButtonText = "Copied ✓";
            AnnounceStatus("Route result copied to clipboard.");
        }
        else
        {
            ReportError("Could not copy to clipboard. Another application may be locking it.");
        }
    }

    private void ClearInputs()
    {
        OriginPicker.Clear();
        DestinationPicker.Clear();
        CruiseSpeedText = string.Empty;
        CurrentResult = null;
        ClearError();
        AnnounceStatus("Inputs cleared.");
    }

    private void LoadHistoryItem(HistoryItemViewModel item)
    {
        ClearError();
        OriginPicker.SetAirport(item.Result.Origin);
        DestinationPicker.SetAirport(item.Result.Destination);
        CruiseSpeedText = item.Result.GroundSpeedKnots.HasValue
            ? item.Result.GroundSpeedKnots.Value.ToString("0.##", CultureInfo.InvariantCulture)
            : string.Empty;
        CurrentResult = item.Result;

        AnnounceStatus($"Loaded from history. {RouteResultFormatter.FormatCalculationAnnouncement(item.Result, SpellIcaoAloud)}");
    }

    private void ClearHistory()
    {
        History.Clear();
        OnPropertyChanged(nameof(HasEmptyHistory));
        ClearHistoryCommand.RaiseCanExecuteChanged();
        AnnounceStatus("Calculation history cleared.");
    }

    private void AddToHistory(RouteCalculationResult result)
    {
        if (History.Count > 0)
        {
            var top = History[0].Result;
            if (string.Equals(top.Origin.Code, result.Origin.Code, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(top.Destination.Code, result.Destination.Code, StringComparison.OrdinalIgnoreCase) &&
                Nullable.Equals(top.GroundSpeedKnots, result.GroundSpeedKnots))
            {
                return;
            }
        }

        History.Insert(0, new HistoryItemViewModel(result, SpellIcaoAloud));
        while (History.Count > MaxHistoryItems)
        {
            History.RemoveAt(History.Count - 1);
        }

        OnPropertyChanged(nameof(HasEmptyHistory));
        ClearHistoryCommand.RaiseCanExecuteChanged();
    }

    private void IncreaseFontScale()
    {
        var idx = Array.IndexOf(FontScaleSteps, FontScalePercent);
        if (idx >= 0 && idx < FontScaleSteps.Length - 1)
        {
            FontScalePercent = FontScaleSteps[idx + 1];
        }
    }

    private void DecreaseFontScale()
    {
        var idx = Array.IndexOf(FontScaleSteps, FontScalePercent);
        if (idx > 0)
        {
            FontScalePercent = FontScaleSteps[idx - 1];
        }
    }

    private void ResetFontScale() => FontScalePercent = 100;

    private void ApplyVisualPreferences()
    {
        _themeService.ApplyTheme(_selectedTheme);
        _themeService.ApplyFontScale(_fontScalePercent);
    }

    private void SaveSettings() =>
        _settingsService.Save(new UserSettings(
            _selectedTheme,
            _fontScalePercent,
            _alwaysOnTop,
            _spellIcaoAloud,
            _autoCheckUpdates));

    private void AnnounceStatus(string message)
    {
        StatusAnnouncementPreview = message;
        _announcer.AnnouncePolite(message);
    }

    private void ReportError(string message)
    {
        ErrorMessage = message;
        StatusAnnouncementPreview = message;
        _announcer.AnnounceAssertive(message);
    }

    private void ClearError() => ErrorMessage = string.Empty;

    private static bool TryParseSpeed(string input, out double speed)
    {
        var trimmed = input.Trim();
        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out speed) ||
            double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out speed))
        {
            return !double.IsNaN(speed) && !double.IsInfinity(speed) && speed > 0.0 && speed <= 5000.0;
        }

        speed = 0;
        return false;
    }

    private static int NormalizeFontScale(int percent)
    {
        var best = FontScaleSteps[0];
        var bestDiff = Math.Abs(percent - best);
        foreach (var step in FontScaleSteps)
        {
            var diff = Math.Abs(percent - step);
            if (diff < bestDiff)
            {
                best = step;
                bestDiff = diff;
            }
        }

        return best;
    }
}
