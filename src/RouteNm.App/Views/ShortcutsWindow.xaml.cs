using System.Windows;

namespace RouteNm.App.Views;

public partial class ShortcutsWindow : Window
{
    public sealed record ShortcutEntry(string Keys, string Description);

    public ShortcutsWindow()
    {
        InitializeComponent();

        ShortcutsListView.ItemsSource = new ShortcutEntry[]
        {
            new("Alt + O", "Focus Origin Airport field"),
            new("Alt + D", "Focus Destination Airport field"),
            new("Down Arrow (in search)", "Move into airport suggestions list"),
            new("Enter / Space (in list)", "Select highlighted airport"),
            new("Escape (in list)", "Close suggestions and return to search box"),
            new("Alt + S or Ctrl + Shift + S", "Swap Origin and Destination airports"),
            new("Alt + K", "Focus optional Cruise Speed (kt) field"),
            new("Enter or Alt + C", "Calculate great-circle distance and bearing"),
            new("Ctrl + Shift + C or Alt + R", "Copy formatted result to clipboard"),
            new("Ctrl + L or Alt + L", "Clear all inputs and current result"),
            new("Alt + H", "Focus Recent History list"),
            new("Ctrl + T", "Toggle Always on Top"),
            new("Ctrl + ,", "Open Settings dialog"),
            new("Ctrl + + / Ctrl + - / Ctrl + 0", "Increase, decrease, or reset text size"),
            new("F1", "Open this Keyboard Shortcuts dialog"),
            new("Alt + F4", "Close RouteNM")
        };
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e) => Close();
}
