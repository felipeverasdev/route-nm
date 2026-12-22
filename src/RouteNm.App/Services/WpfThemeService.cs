using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;

namespace RouteNm.App.Services;

public sealed class WpfThemeService : IThemeService, IDisposable
{
    private const string LightColorsUri = "Themes/LightColors.xaml";
    private const string DarkColorsUri = "Themes/DarkColors.xaml";
    private const string HighContrastColorsUri = "Themes/HighContrastColors.xaml";

    private AppThemePreference _currentPreference = AppThemePreference.System;
    private ResourceDictionary? _activePaletteDictionary;

    public WpfThemeService()
    {
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public bool IsHighContrastActive => SystemParameters.HighContrast;

    public event EventHandler? HighContrastChanged;

    public void ApplyTheme(AppThemePreference preference)
    {
        _currentPreference = preference;

        if (Application.Current is null)
        {
            return;
        }

        if (SystemParameters.HighContrast)
        {
            Application.Current.ThemeMode = ThemeMode.None;
            SwapColorDictionary(HighContrastColorsUri);
            return;
        }

        var (themeMode, paletteUri) = preference switch
        {
            AppThemePreference.Light => (ThemeMode.Light, LightColorsUri),
            AppThemePreference.Dark => (ThemeMode.Dark, DarkColorsUri),
            _ => (ThemeMode.System, IsWindowsDarkMode() ? DarkColorsUri : LightColorsUri)
        };

        Application.Current.ThemeMode = themeMode;
        SwapColorDictionary(paletteUri);
    }

    public void ApplyFontScale(int scalePercent)
    {
        if (Application.Current is null)
        {
            return;
        }

        var clamped = Math.Clamp(scalePercent, 100, 175);
        var factor = clamped / 100.0;
        var res = Application.Current.Resources;

        res["BaseFontSize"] = Math.Round(14.0 * factor, 1);
        res["SmallFontSize"] = Math.Round(12.0 * factor, 1);
        res["SectionFontSize"] = Math.Round(16.0 * factor, 1);
        res["TitleFontSize"] = Math.Round(22.0 * factor, 1);
        res["HeroFontSize"] = Math.Round(34.0 * factor, 1);
    }

    private void SwapColorDictionary(string relativeUri)
    {
        var merged = Application.Current.Resources.MergedDictionaries;
        if (_activePaletteDictionary is not null)
        {
            merged.Remove(_activePaletteDictionary);
        }

        var next = new ResourceDictionary
        {
            Source = new Uri(relativeUri, UriKind.Relative)
        };
        merged.Insert(0, next);
        _activePaletteDictionary = next;
    }

    private static bool IsWindowsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            return val is int intVal && intVal == 0;
        }
        catch
        {
            return false;
        }
    }

    private void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                ApplyTheme(_currentPreference);
                HighContrastChanged?.Invoke(this, EventArgs.Empty);
            });
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _currentPreference == AppThemePreference.System)
        {
            Application.Current?.Dispatcher.BeginInvoke(() => ApplyTheme(_currentPreference));
        }
    }

    public void Dispose()
    {
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }
}
