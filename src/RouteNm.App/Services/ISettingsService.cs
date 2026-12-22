namespace RouteNm.App.Services;

public enum AppThemePreference
{
    System,
    Light,
    Dark
}

public sealed record UserSettings(
    AppThemePreference ThemePreference = AppThemePreference.System,
    int FontScalePercent = 100,
    bool AlwaysOnTop = false,
    bool SpellIcaoAloud = true,
    bool AutoCheckUpdates = true);

public interface ISettingsService
{
    UserSettings Load();
    void Save(UserSettings settings);
}
