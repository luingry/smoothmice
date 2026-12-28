<p align="center">
  <img src="docs/logo.png" alt="SmoothMice logo: a mouse with its scroll wheel" width="112" height="112" />
</p>

<h1 align="center">SmoothMice</h1>

<p align="center">
  <strong>Smooth scrolling for any mouse, in every Windows app.</strong><br />
  Your wheel glides instead of jumping, with acceleration and a different feel for each app if you want one.
</p>

<p align="center">
  <a href="https://github.com/luingry/smoothmice/releases/latest"><img src="https://img.shields.io/github/v/release/luingry/smoothmice?style=flat-square&label=release&color=F2A65A" alt="Latest release" /></a>
  <img src="https://img.shields.io/badge/SwissTechKnife-module-E8743C?style=flat-square" alt="Also a SwissTechKnife module" />
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=flat-square&logo=windows&logoColor=white" alt="Windows 10 | 11" />
  <img src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat-square" alt=".NET Framework 4.8" />
  <img src="https://img.shields.io/badge/language-English-555?style=flat-square" alt="English" />
  <img src="https://img.shields.io/badge/license-MIT-555?style=flat-square" alt="MIT license" />
</p>

<p align="center">
  <a href="https://github.com/luingry/smoothmice/releases/latest"><b>⬇ Download for Windows</b></a>
  &nbsp;·&nbsp;
  <a href="#how-it-works">How it works</a>
  &nbsp;·&nbsp;
  <a href="#swisstechknife-module">SwissTechKnife module</a>
  &nbsp;·&nbsp;
  <a href="#for-developers">For developers</a>
</p>

<p align="center">
  <img src="docs/app-preview.png" alt="The SmoothMice window: app profile at the top, animation and acceleration settings in the middle, updates and tools below" width="380" />
</p>

## Why

On Windows, each click of the wheel makes the page jump a few lines. Your eyes lose the place, and long pages take a lot of wheel.

SmoothMice turns each click into a short, fluid movement. It works with the mouse you already have, in the apps you already use.

- **Smooth everywhere.** Browsers, editors, Explorer and chats all scroll the same way.
- **Faster when you need it.** Spin the wheel quickly and it covers more distance; turn it slowly and it stays precise.
- **A profile for each app.** Keep one feel for everything, and change it only where you want something different.
- **Steps aside in games.** One option turns it off in games automatically.
- **Light and quiet.** It lives in the notification area and nothing about how you use your PC is sent anywhere.

## Getting started

1. Download `SmoothMice_Setup_<version>.exe` from the [latest release](https://github.com/luingry/smoothmice/releases/latest) and run it. No administrator rights needed.
2. Leave **Start SmoothMice when Windows starts** checked to have it every day.
3. Scroll. It already works with the default settings.

Windows may warn about an unknown publisher, because the installer is not signed: **More info** → **Run anyway**.

## How it works

| You want to… | Do this |
|---|---|
| Open the settings | Double-click the icon in the notification area, or right-click it → **Open settings** |
| Turn it off for a moment | Right-click the icon → **Disable** |
| Scroll farther with each click | Raise **Step size** |
| Make the movement longer or snappier | Change **Animation time** |
| Change how much speed adds distance | Pick a **Curve preset**, or adjust **Exponent** and **Max multiplier** |
| Use other settings in one app | Click **+** and choose an open window or the program's file. Pick the profile in the list to edit it |
| Leave one app alone | Create a profile for it and uncheck **Enabled** |
| Keep it out of games | Check **Do not activate in games** |
| Switch between light and dark | Click the button at the top left |
| Go back to the original settings | **Reset all profiles** |

SmoothMice checks for new versions at the interval you choose under **Updates**.

### Mice with a free-spin wheel

Some mice let the wheel spin freely, and it can rock a little when you lift the mouse or put it down, scrolling the page by accident. **Free-Spin Inertia Suppression (beta)** drops that unwanted movement. Try **Read-only** first to see what it would block, then switch to **Suppress**. For any other mouse, leave it off.

### Is my wheel faulty?

**Scroll logs** shows every movement of the wheel as it arrives, before any smoothing, and marks sudden bursts and direction changes. It is a good way to see whether an erratic scroll comes from the mouse itself. Test in another app, port or computer before blaming the hardware.

## SwissTechKnife module

SmoothMice is also a module of [SwissTechKnife](https://github.com/luingry/SwissTechKnife), the app that brings small Windows tools together. Open SwissTechKnife → **Modules** → **SmoothMice** → **Install**.

Your settings are copied from the standalone app the first time. From then on SwissTechKnife starts, updates and closes it for you. To change something, open the module's page and click **Abrir SmoothMice**, or double-click its icon in the notification area.

The two never run together: while the standalone app is open, the module waits, and it takes over when you close it.

## Where your data lives

Profiles and settings are in `%APPDATA%\SmoothMice\settings.json`, or in the module's data folder inside SwissTechKnife. SmoothMice has no account and no telemetry; it goes online only to look for updates.

## Good to know

- SmoothMice has to be running to smooth the scroll. Closing the window keeps it in the notification area; **Exit** in the icon's menu closes it for good.
- A few apps handle the wheel in their own way. If one feels odd, turn SmoothMice off just for it with a profile, and [open an issue](https://github.com/luingry/smoothmice/issues).

## Requirements

Windows 10 or 11 (64-bit). .NET Framework 4.8 is already part of Windows.

## For developers

```powershell
dotnet build SmoothMice.sln -c Release
dotnet test SmoothMice.sln -c Release
.\installer\build-installer.ps1               # installer (Inno Setup 6)
powershell -File scripts/pack-module.ps1      # SwissTechKnife module package
```

- [Build, diagnostics, installer and module](docs/DEVELOPMENT.md)
- Version history: [release-notes.md](release-notes.md)
- Known problems and their fixes: [ERRORS.md](ERRORS.md)

Issues and pull requests are welcome.

## License

[MIT](LICENSE) © luingry
