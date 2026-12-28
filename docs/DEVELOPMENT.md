# Development

## Tools

- Windows 10/11 x64
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), only to build. The app targets .NET Framework 4.8, which ships with Windows; the test project targets .NET 8.
- [Inno Setup 6](https://jrsoftware.org/isdl.php), only for the installer

```powershell
winget install --id Microsoft.DotNet.SDK.8 -e --accept-package-agreements --accept-source-agreements
winget install --id JRSoftware.InnoSetup -e --accept-package-agreements --accept-source-agreements
```

Inno may install under `%LocalAppData%\Programs\Inno Setup 6\`; [installer/build-installer.ps1](../installer/build-installer.ps1) checks that path first.

## Build, run and test

```powershell
dotnet build SmoothMice.sln -c Release
dotnet run --project src/SmoothMice.App/SmoothMice.App.csproj -c Release
dotnet test SmoothMice.sln -c Release
```

The version is `Version` in [Directory.Build.props](../Directory.Build.props). Read [release-notes.md](../release-notes.md) before changing it.

## Installer

```powershell
.\installer\build-installer.ps1
```

Or double-click `installer\build-installer.cmd`, which pauses at the end. The script publishes the app and passes the version to Inno. Output: `artifacts\installer\SmoothMice_Setup_{version}.exe`.

The published binary is `src/SmoothMice.App/bin/Release/net48/publish/SmoothMice-{version}.exe`; the installer copies it, with the DLLs it needs, as `SmoothMice.exe`.

Manual steps: `dotnet publish` as in the script, then `ISCC.exe /DMyAppVersion=x.y.z /DMyPublishedExe=SmoothMice-x.y.z.exe installer\SmoothMice.Installer.iss`, with values matching `Directory.Build.props`.

## Wheel pulse diagnostics

**Scroll logs**, at the bottom of the window, shows the raw physical pulses the hook receives, live and before smoothing: relative and UTC time, axis, delta/direction, interval since the previous pulse on the same axis, the count within a 120 ms window, and burst/reversal markers.

- **Clear** resets rows, totals and analysis before a controlled test.
- The view keeps the 500 most recent pulses. Under overload, old pulses or those exceeding the local queue are dropped and the status shows the total.
- This window creates no file and does not start the diagnostics writer.

**Burst** marks every pulse that completes or stays within a window of 4 or more same-axis pulses in 120 ms, so the total counts *marked pulses*, not distinct episodes. **Reversal** marks a direction change on the same axis within 150 ms. Both are heuristics for finding stretches worth comparing against the wheel's physical movement; on their own they do not prove a hardware defect.

To also save the capture as NDJSON:

```powershell
dotnet run --project src/SmoothMice.App/SmoothMice.App.csproj -c Release -- --scroll-log
```

Each run with the option creates one file per session in `%LOCALAPPDATA%\SmoothMice\Diagnostics` (`scroll-pulses-...ndjson`). Without it there is no file and no persistence thread. The file and the live window can be used together. Pulses Windows flags as injected (`LLMHF_INJECTED`), including those SmoothMice generates, are excluded.

The file has a header line with the thresholds and one line per pulse: `utc` and `monotonic_ticks`, `axis`, `delta`/`direction`, `interval_ms`, `burst_120ms_count`, `short_burst`, `rapid_reversal`, `shift`, and the screen position `x`/`y`. The last line reports `records_written` and `dropped_pulses`. The queue is capped at 4,096 pulses and the file at 100,000 pulse lines; drops show up in the final summary, so the hook is never delayed.

## Manual smoke tests

1. Launch the app and confirm the defaults match your baseline profile.
2. **Enabled** off: the wheel behaves like the Windows default (no interception).
3. **Enabled** on: scrolling in Explorer, Chrome and VS Code feels smoothed.
4. Horizontal wheel (touchpad or tilt wheel): with `HorizontalSmoothness` on in the profile (`settings.json`; the window has no switch for it), horizontal deltas are smoothed.
5. Create an app profile and check that it overrides the global one for that executable.
6. **Auto start on login**: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\SmoothMice` points to the installed `SmoothMice.exe`.
7. Tray menu: Open settings, Enable/Disable, Exit.

## SwissTechKnife module

`src/SmoothMice.Module` packages SmoothMice as a [SwissTechKnife](https://github.com/luingry/SwissTechKnife) module (`smooth-mice`, activation `startup`). The module is a thin supervisor: it runs the regular app in its own process (`SmoothMice.Hosted.exe --hosted --parent <pid> --data <module data folder>`), so the mouse hook never shares the host's UI thread, GC or crashes. The module page shows the status and an **Abrir SmoothMice** button that opens the usual window.

Hosted mode differences:

- Settings live in the module's data folder, copied once from `%APPDATA%\SmoothMice` on first run.
- No tray icon, update check or Run-key auto-start: the host owns them.
- It exits with the host or when the module is disabled.
- The single-instance mutex is shared with the standalone app, so the two never hook the mouse together: while a standalone SmoothMice runs, the module waits and takes over when it exits.
- The module restarts the app after a crash, at most 3 times a minute.

```powershell
powershell -File scripts/pack-module.ps1   # artifacts\module\smooth-mice-<ver>.zip + sha256/size
```

`src/SmoothMice.Module/lib/SwissTechKnife.Sdk.dll` is a compile-only reference copied from a SwissTechKnife build; it is never packaged.

Release the zip as a GitHub release asset under a `module-v<ver>` tag created with `--latest=false` (the app's update check reads `releases/latest`), then put its URL, sha256 and size in the host's `catalog/catalog.json`. Every repack changes the hash (zip timestamps), so upload exactly the zip whose hash is in the catalog.
