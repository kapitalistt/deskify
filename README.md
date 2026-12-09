# Deskify

Deskify brings wallpaper-tinted live panels, desktop widgets, and taskbar customization together in one Windows app.

[Download for Windows x64](https://github.com/kapitalistt/deskify/releases/latest) · [Report an issue](https://github.com/kapitalistt/deskify/issues) · [MIT License](LICENSE)

![Deskify home screen showing the Tweaks, Desktop, Personalization, Nimbus, Battery Hub, and Settings sections](assets/deskify-screenshot.jpg)

## What you can do

| Feature | On your desktop |
| --- | --- |
| **Nimbus** | Arrange live panels as chips, a bar, an island, or a game overlay. Tint them from your wallpaper or choose a palette. |
| **Widgets and Quick Launcher** | Keep glanceable information on the desktop and open apps from the keyboard. |
| **Battery Hub** | Check supported wireless devices from a taskbar widget. |
| **Seasonal effects** | Add effects such as falling snow to the desktop. |
| **Windows tweaks** | Customize the taskbar, tray, Start menu, and Explorer through [Windhawk](https://windhawk.net/). |
| **Saved setups** | Switch between personal layouts and export configurations to reuse them later. |

## Get started

1. Download the Windows x64 ZIP from [GitHub Releases](https://github.com/kapitalistt/deskify/releases/latest).
2. Extract the entire ZIP and run `Deskify.exe` from the extracted folder.
3. Open **Nimbus → Panels** to set up a live panel, then choose **Look → From the wallpaper** to match it to your desktop.

Deskify runs on Windows 10 and 11. Install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if it is missing. Windhawk is required for the tweaks it powers.

## Build from source

Use Windows and the .NET 10 SDK or later.

```powershell
dotnet build src/Deskify.App/Deskify.App.csproj -p:Platform=x64
dotnet test tests/Deskify.Core.Tests/Deskify.Core.Tests.csproj -p:Platform=x64
```

Debug output: `src/Deskify.App/bin/x64/Debug/net10.0-windows10.0.19041.0/win-x64/Deskify.exe`

To publish an unpackaged release to `artifacts/Deskify`, run:

```powershell
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

The [WinUI 3 app](src/Deskify.App), [core services](src/Deskify.Core), and [tests](tests/Deskify.Core.Tests) are separate projects. Settings, saved setups, logs, and backups live in `%LOCALAPPDATA%\Deskify`.

## License

Deskify is available under the [MIT License](LICENSE). See the [third-party notices](THIRD-PARTY-NOTICES.md) for bundled dependencies.
