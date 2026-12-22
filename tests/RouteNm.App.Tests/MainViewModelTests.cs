using System.IO;
using System.Text;
using RouteNm.App.Services;
using RouteNm.App.ViewModels;
using RouteNm.Core.Services;

namespace RouteNm.App.Tests;

public sealed class MainViewModelTests
{
    private sealed class FakeAnnouncer : IAccessibilityAnnouncer
    {
        public List<string> PoliteMessages { get; } = [];
        public List<string> AssertiveMessages { get; } = [];

        public void AnnouncePolite(string message) => PoliteMessages.Add(message);
        public void AnnounceAssertive(string message) => AssertiveMessages.Add(message);
    }

    private sealed class FakeClipboard : IClipboardService
    {
        public string? LastCopiedText { get; private set; }
        public bool ShouldSucceed { get; set; } = true;

        public bool TrySetText(string text)
        {
            if (!ShouldSucceed)
            {
                return false;
            }

            LastCopiedText = text;
            return true;
        }
    }

    private sealed class FakeThemeService : IThemeService
    {
        public bool IsHighContrastActive { get; set; }
        public AppThemePreference? LastAppliedTheme { get; private set; }
        public int? LastAppliedFontScale { get; private set; }

        public event EventHandler? HighContrastChanged;

        public void ApplyTheme(AppThemePreference preference) => LastAppliedTheme = preference;
        public void ApplyFontScale(int scalePercent) => LastAppliedFontScale = scalePercent;

        public void SimulateHighContrast(bool active)
        {
            IsHighContrastActive = active;
            HighContrastChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class FakeSettingsService : ISettingsService
    {
        public UserSettings Current { get; set; } = new();
        public int SaveCount { get; private set; }

        public UserSettings Load() => Current;

        public void Save(UserSettings settings)
        {
            Current = settings;
            SaveCount++;
        }
    }

    private static IAirportCatalog CreateTestCatalog()
    {
        const string tsv =
            "Code\tIcaoCode\tIataCode\tName\tMunicipality\tCountryCode\tType\tLatitudeDeg\tLongitudeDeg\tElevationFt\n" +
            "SBGR\tSBGR\tGRU\tGuarulhos International Airport\tSão Paulo\tBR\tlarge_airport\t-23.435556\t-46.473056\t2461\n" +
            "KJFK\tKJFK\tJFK\tJohn F Kennedy International Airport\tNew York\tUS\tlarge_airport\t40.639447\t-73.779317\t13\n" +
            "EGLL\tEGLL\tLHR\tLondon Heathrow Airport\tLondon\tGB\tlarge_airport\t51.4706\t-0.461941\t83\n";

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(tsv));
        return AirportCatalog.LoadFromStream(ms, isGzipped: false);
    }

    private static (MainViewModel Vm, FakeAnnouncer Announcer, FakeClipboard Clipboard, FakeThemeService Theme, FakeSettingsService Settings)
        CreateSut(UserSettings? initialSettings = null)
    {
        var announcer = new FakeAnnouncer();
        var clipboard = new FakeClipboard();
        var theme = new FakeThemeService();
        var settings = new FakeSettingsService { Current = initialSettings ?? new UserSettings() };

        var vm = new MainViewModel(
            new GreatCircleCalculator(),
            announcer,
            clipboard,
            theme,
            settings,
            CreateTestCatalog());

        return (vm, announcer, clipboard, theme, settings);
    }

    [Fact]
    public void Calculate_ValidIcaoCodes_ComputesResultAddsHistoryAndAnnouncesPolite()
    {
        var (vm, announcer, _, _, _) = CreateSut();

        vm.OriginPicker.QueryText = "SBGR";
        vm.DestinationPicker.QueryText = "KJFK";
        vm.CalculateCommand.Execute(null);

        Assert.False(vm.HasError);
        Assert.True(vm.HasResult);
        Assert.NotNull(vm.CurrentResult);
        Assert.InRange(vm.CurrentResult.DistanceNm, 4120.0, 4130.0);
        Assert.Single(vm.History);
        Assert.Contains(announcer.PoliteMessages, m => m.Contains("S B G R to K J F K") && m.Contains("nautical miles"));
    }

    [Fact]
    public void Calculate_SameOriginAndDestination_SetsErrorAndAnnouncesAssertive()
    {
        var (vm, announcer, _, _, _) = CreateSut();

        vm.OriginPicker.QueryText = "SBGR";
        vm.DestinationPicker.QueryText = "GRU";
        vm.CalculateCommand.Execute(null);

        Assert.True(vm.HasError);
        Assert.False(vm.HasResult);
        Assert.NotEmpty(announcer.AssertiveMessages);
        Assert.Contains("different airports", vm.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Calculate_InvalidCruiseSpeed_SetsErrorAndAnnouncesAssertive()
    {
        var (vm, announcer, _, _, _) = CreateSut();

        vm.OriginPicker.QueryText = "SBGR";
        vm.DestinationPicker.QueryText = "KJFK";
        vm.CruiseSpeedText = "-120";
        vm.CalculateCommand.Execute(null);

        Assert.True(vm.HasError);
        Assert.NotEmpty(announcer.AssertiveMessages);
    }

    [Fact]
    public void Calculate_ValidCruiseSpeed_ComputesEteAndCopiesToClipboard()
    {
        var (vm, announcer, clipboard, _, _) = CreateSut();

        vm.OriginPicker.QueryText = "KJFK";
        vm.DestinationPicker.QueryText = "EGLL";
        vm.CruiseSpeedText = "450";
        vm.CalculateCommand.Execute(null);

        Assert.True(vm.HasEte);
        Assert.Contains("450 kt", vm.EteText);

        vm.CopyResultCommand.Execute(null);
        Assert.NotNull(clipboard.LastCopiedText);
        Assert.Contains("KJFK -> EGLL", clipboard.LastCopiedText);
        Assert.Contains("450 kt", clipboard.LastCopiedText);
        Assert.Contains("Route result copied to clipboard.", announcer.PoliteMessages);
    }

    [Fact]
    public void Swap_WithActiveResult_SwapsAirportsAndRecalculates()
    {
        var (vm, _, _, _, _) = CreateSut();

        vm.OriginPicker.QueryText = "SBGR";
        vm.DestinationPicker.QueryText = "KJFK";
        vm.CalculateCommand.Execute(null);

        vm.SwapCommand.Execute(null);

        Assert.Equal("KJFK", vm.OriginPicker.SelectedAirport?.Code);
        Assert.Equal("SBGR", vm.DestinationPicker.SelectedAirport?.Code);
        Assert.Equal("KJFK", vm.CurrentResult?.Origin.Code);
        Assert.Equal("SBGR", vm.CurrentResult?.Destination.Code);
        Assert.Equal(2, vm.History.Count);
    }

    [Fact]
    public void LoadHistoryItem_RestoresOriginDestinationAndCruiseSpeed()
    {
        var (vm, announcer, _, _, _) = CreateSut();

        vm.OriginPicker.QueryText = "KJFK";
        vm.DestinationPicker.QueryText = "EGLL";
        vm.CruiseSpeedText = "480";
        vm.CalculateCommand.Execute(null);

        var historyItem = vm.History[0];
        vm.ClearCommand.Execute(null);
        Assert.False(vm.HasResult);

        vm.LoadHistoryItemCommand.Execute(historyItem);

        Assert.True(vm.HasResult);
        Assert.Equal("KJFK", vm.OriginPicker.SelectedAirport?.Code);
        Assert.Equal("EGLL", vm.DestinationPicker.SelectedAirport?.Code);
        Assert.Equal("480", vm.CruiseSpeedText);
        Assert.Contains(announcer.PoliteMessages, m => m.Contains("Loaded from history."));
    }

    [Fact]
    public void FontScaleCommands_StepAndClampAndPersistSettings()
    {
        var (vm, _, _, theme, settings) = CreateSut();

        Assert.Equal(100, vm.FontScalePercent);
        Assert.False(vm.DecreaseFontScaleCommand.CanExecute(null));

        vm.IncreaseFontScaleCommand.Execute(null);
        Assert.Equal(115, vm.FontScalePercent);
        Assert.Equal(115, theme.LastAppliedFontScale);
        Assert.Equal(115, settings.Current.FontScalePercent);

        vm.ResetFontScaleCommand.Execute(null);
        Assert.Equal(100, vm.FontScalePercent);
    }

    [Fact]
    public void SpellIcaoAloudAndAlwaysOnTop_PersistAndUpdateAnnouncements()
    {
        var (vm, announcer, _, _, settings) = CreateSut();

        vm.SpellIcaoAloud = false;
        Assert.False(settings.Current.SpellIcaoAloud);

        vm.OriginPicker.QueryText = "SBGR";
        vm.DestinationPicker.QueryText = "KJFK";
        vm.CalculateCommand.Execute(null);

        Assert.Contains(announcer.PoliteMessages, m => m.Contains("SBGR to KJFK"));

        vm.ToggleAlwaysOnTopCommand.Execute(null);
        Assert.True(vm.AlwaysOnTop);
        Assert.True(settings.Current.AlwaysOnTop);
    }

    [Fact]
    public void HighContrastChange_UpdatesCanSelectTheme()
    {
        var (vm, _, _, theme, _) = CreateSut();
        Assert.True(vm.CanSelectTheme);

        theme.SimulateHighContrast(true);

        Assert.True(vm.IsHighContrastActive);
        Assert.False(vm.CanSelectTheme);
    }

    [Fact]
    public void AutoCheckUpdates_TogglesAndPersistsSetting()
    {
        var (vm, _, _, _, settings) = CreateSut();
        Assert.True(vm.AutoCheckUpdates);

        vm.AutoCheckUpdates = false;
        Assert.False(settings.Current.AutoCheckUpdates);
    }
}
