namespace RouteNm.App.Services;

public interface IThemeService
{
    bool IsHighContrastActive { get; }
    event EventHandler? HighContrastChanged;
    void ApplyTheme(AppThemePreference preference);
    void ApplyFontScale(int scalePercent);
}
