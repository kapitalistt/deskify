# Deskify

Windows 10/11 customization suite: tweaks, desktop widgets, live panels, battery monitor and seasonal effects in one app.

## Download

Download the Windows x64 ZIP from [GitHub Releases](https://github.com/kapitalistt/deskify/releases/latest) and extract the whole archive before running `Deskify.exe`. Install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if needed.

## Build

Requirements: .NET SDK 10+ (SDK 11 works), Windows 10 1809 or later.

```powershell
dotnet build src/Deskify.App -p:Platform=x64
dotnet test tests/Deskify.Core.Tests
```

Debug output: `src/Deskify.App/bin/x64/Debug/net10.0-windows10.0.19041.0/win-x64/Deskify.exe`

Release build to a fixed folder (`artifacts\Deskify\Deskify.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

Unpackaged; the Windows App SDK runtime is copied next to the exe. Needs the .NET 10 Desktop Runtime.

## Layout

```
src/Deskify.Core     UI-free services: settings (JSON, atomic save, backup), configs (named saved setups), logging, paths,
                     autostart, Windows version,
                     design models (SurfaceStyle presets, colors/accent shades), hotkey parsing
src/Deskify.App      WinUI 3 app
  Design/            design tokens, shared styles, heading style, shared controls (PageHeader, SectionLabel, SettingCard,
                     ColorPickerButton, LabeledSlider, HotkeyBox), Surfaces/ (SurfacePresenter: the renderer every widget/panel uses)
  Shell/             main window (top bar, search, config menu), animated sidebar, tray icon, message window, appearance (theme, accent, Mica/Acrylic)
  Services/          hotkeys, search index, config actions and dialogs, wallpaper loader, font list
  Modules/           IModule contract + registry; sections and their subsection pages
  Pages/             section pages
tests/               unit tests for Deskify.Core
tools/make_icon.py   regenerates assets/deskify.ico / .png
tools/publish.ps1    Release build into artifacts/Deskify
```

User data: `%LOCALAPPDATA%\Deskify` (`settings.json`, `settings.json.bak`, `configs\`, `logs\`, `backups\`).

## License

Deskify is available under the [MIT License](LICENSE). Third-party components are distributed under their respective terms. The Windows release includes their notices.
