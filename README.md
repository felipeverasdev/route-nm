# RouteNM

A lightweight, 100% offline, and fully accessible Windows desktop tool (.NET 10 WPF) for virtual pilots to calculate the great-circle distance in **nautical miles (NM)**, **initial true bearing**, unit conversions, and optional **Estimated Time Enroute (ETE)** between any two distinct airports.

---

## Key Features

- **Geodesic Precision (WGS-84)**: Computes distance and initial/final true bearings using Vincenty's inverse formula on the WGS-84 ellipsoid, with automatic spherical Haversine fallback for antipodal points.
- **100% Offline Airport Catalog**: Ships with an embedded compressed dataset of **49,839 airports** built from [OurAirports](https://ourairports.com/data/) (Public Domain). Search by **ICAO**, **IATA**, **airport name**, or **city/municipality** (diacritic-insensitive, e.g., `sao paulo` finds `São Paulo`, `zurich` finds `Zürich`).
- **Flight Planning Helpers**:
  - **Initial True Bearing** (`000°`–`359°`)
  - **Swap Origin & Destination** (`Ctrl+Shift+S` / `Alt+S`)
  - **Unit Conversions** in kilometers (`km`) and statute miles (`sm`)
  - **Optional ETE** by entering cruise/ground speed in knots (`kt`)
  - **Copy Formatted Result** to clipboard (`Ctrl+Shift+C` / `Alt+R`)
  - **Recent Session History** (reload any previous calculation with `Enter` or double-click)
  - **Always on Top** (`Ctrl+T`) for keeping RouteNM visible alongside your flight simulator
  - **Automatic Updates**: Checks GitHub Releases on startup (or manually in **Settings**), asks confirmation to download with SHA-256 verification, and asks confirmation to install and restart

---

## Accessibility First

RouteNM is designed from the ground up to be equally effortless for sighted pilots, low-vision pilots, and blind pilots using screen readers (**NVDA**, **JAWS**, **Windows Narrator**):

- **Screen Reader Live Regions**: Automatic UI Automation (`LiveRegionChanged`) announcements (`Polite` for selections, results, and settings; `Assertive` for validation errors).
- **Spell ICAO Codes Aloud**: Enabled by default so codes like `SBGR` are spoken clearly as `S B G R` instead of being mispronounced as words (can be toggled in the toolbar).
- **100% Keyboard Navigation**: Logical Tab order, AccessKeys, arrow-key suggestion browsing, high-visibility focus rings, and a dedicated **Keyboard Shortcuts (`F1`)** dialog.
- **Windows High Contrast & Themes**: Automatically detects `SystemParameters.HighContrast` and switches to `SystemColors`, alongside WCAG-compliant **Light**, **Dark**, and **System** Fluent themes.
- **Scalable Typography**: Adjust text size from `100%` to `175%` (`Ctrl++` / `Ctrl+-` / `Ctrl+0`) with a scrollable layout that prevents clipping.

---

## Keyboard Shortcuts

| Shortcut | Action |
| --- | --- |
| `Alt + O` | Focus Origin Airport field |
| `Alt + D` | Focus Destination Airport field |
| `Down Arrow` (in search) | Move into airport suggestions list |
| `Enter` / `Space` (in list) | Select highlighted airport |
| `Escape` (in list) | Close suggestions and return to search box |
| `Alt + S` or `Ctrl + Shift + S` | Swap Origin and Destination airports |
| `Alt + K` | Focus optional Cruise Speed (`kt`) field |
| `Enter` or `Alt + C` | Calculate great-circle distance and bearing |
| `Ctrl + Shift + C` or `Alt + R` | Copy formatted result to clipboard |
| `Ctrl + L` or `Alt + L` | Clear all inputs and current result |
| `Alt + H` | Focus Recent History list |
| `Ctrl + T` | Toggle Always on Top |
| `Ctrl + ,` | Open Settings dialog |
| `Ctrl + +` / `Ctrl + -` / `Ctrl + 0` | Increase, decrease, or reset text size |
| `F1` | Open Keyboard Shortcuts dialog |
| `Alt + F4` (or **Close** button) | Close RouteNM |

---

## Architecture

- `src/RouteNm.Core` — Geodesic math (`GreatCircleCalculator`), offline airport catalog (`AirportCatalog`), diacritic-insensitive search (`TextNormalizer`), and accessible/clipboard formatters (`RouteResultFormatter`).
- `src/RouteNm.App` — .NET 10 WPF Fluent UI (`MainWindow`, `SettingsWindow`, `UpdateWindow`, `ShortcutsWindow`, `AirportPickerControl`), MVVM ViewModels, UIA live-region announcer, High Contrast / Light / Dark theme service, GitHub Releases auto-updater (`GitHubUpdateService`), and JSON user settings (`%LocalAppData%\RouteNm\settings.json`).
- `tests/RouteNm.Core.Tests` — Unit tests for WGS-84 calculations, antipodal fallback, OurAirports catalog search, and screen-reader/clipboard formatters.
- `tests/RouteNm.App.Tests` — Unit tests for `MainViewModel`, keyboard/swap/history flows, font scaling, and accessibility announcements.
- `tools/BuildAirportDataset.ps1` — PowerShell script to refresh `src/RouteNm.Core/Data/airports.tsv.gz` from OurAirports.

---

## Getting Started

### Prerequisites

- Windows 10 or Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

### Build, Test, and Run

```powershell
# Run all unit tests (Core + App)
dotnet test -c Release

# Run the WPF desktop application
dotnet run --project src/RouteNm.App

# Publish a self-contained single-file Windows executable
dotnet publish src/RouteNm.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

---

## Data & License

- **Airport Data**: [OurAirports](https://ourairports.com/data/) (Public Domain).
- **License**: [MIT](LICENSE)
