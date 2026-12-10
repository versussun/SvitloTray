# Svitlo — power outage schedule in the tray (.NET MAUI, Windows and Android)

The notification area icon shows how much time is left until the power state changes:

- **green** — power is on, the number is minutes until the outage;
- **red** — power is off, the number is minutes until power comes back;
- **yellow** — "possible outage" according to the schedule;
- more than 99 minutes is shown in hours (`3h` in English, `3г` in Ukrainian); `—` means no changes until the end of the known schedule.

Hovering shows a tooltip, e.g. "Power is on / Outage at 15:00 (in 1 h 25 min) / &lt;settlement&gt;, &lt;street&gt; &lt;house&gt; · queue 1.1".
Left click opens the window, right click opens the menu (show/hide widget, Refresh, Open on the site, Exit). The window's close button hides it to the tray.

The optional desktop widget is a compact, frameless window that sits on the desktop (every other window covers it) with the current state, next change, address and last update time. Enable it in **Address and settings → Notifications and startup**, or toggle it from the tray icon's context menu. It opens near the lower-right corner of the current monitor.

The main window shows the current state and a countdown, schedule bars for today and tomorrow, address selection, notifications N minutes before a change, a notice when the schedule changes or tomorrow's schedule appears, and autostart with Windows.

## Download

**[⬇ Latest release](https://github.com/versussun/SvitloTray/releases/latest)** — two options, no .NET installation needed either way:

- **Installer** `SvitloTray-<version>-setup.exe` (recommended): installs for the current user into `%LocalAppData%\Programs\SvitloTray` without administrator rights, adds a Start menu shortcut and an uninstaller (Settings → Apps). Running a newer installer upgrades the app in place.
- **Portable** `SvitloTray-<version>-win-x64.zip`: unpack to any folder and run `SvitloTray.exe`.

Requires Windows 10 1809+ or Windows 11 (x64).

The app is not code-signed, so Windows SmartScreen may show "Windows protected your PC" on the first run: click **More info → Run anyway**.

## Releasing a new version

Releases are built by GitHub Actions ([.github/workflows/release.yml](.github/workflows/release.yml)). Push a version tag and the workflow builds a self-contained package, makes the zip and the Inno Setup installer ([installer/SvitloTray.iss](installer/SvitloTray.iss)) and publishes a GitHub Release with both attached. A manual run (Actions → Release → Run workflow) builds the same files as workflow artifacts without creating a release.

```powershell
git tag v1.1.0
git push origin v1.1.0
```

The version from the tag is stamped into the app (`ApplicationDisplayVersion`).

## Languages

The interface is available in **Ukrainian** (default) and **English**. Switch it in *Address and settings → Language*; the window, tray tooltip, tray menu and notifications change right after saving.
All strings live in `Core/Localization.cs` (class `S`, each entry has a Ukrainian and an English variant).

## Where the data comes from

Neither energy-ua.info nor Chernihivoblenergo has a public API. The regional utility only returns the queue schedule and the address-to-queue lookup after a Turnstile captcha.
So the app does what the energy-ua.info site does itself. The site renders pages on the server and embeds the data as JSON right in the HTML:

| Page | JSON in `<script id=…>` |
|---|---|
| `/` | `homeCityPayload` — settlements |
| `/select/{city}` | `selectPagePayload` — streets |
| `/select/{city}/{street}` | `selectPagePayload` — houses |
| `/grafik/{city}/{street}/{house}` | `schedulePayload` — schedule + queue in `.queue-badge` |
| `/cherga/2-1` | `schedulePayload` — schedule of queue 2.1 |

`schedulePayload` looks like this (time is in minutes since midnight, Kyiv time):

```json
{"today":[{"from":510,"to":900,"status":"red"}],"tomorrow":[],"tomorrowAvailable":false,
 "dates":{"today":"19.11.2026","tomorrow":"20.11.2026"},"isCurrentlyOff":true,"isEmergency":false}
```

`Core/ScheduleCalculator.GetSegments` is a direct port of `getSegments()` from the site's `assets/js/schedule-live.js`. The day is split at every boundary; `red` wins over `yellow`, `yellow` wins over `green`; adjacent pieces with the same status are merged.
On top of that, the app joins "today" and "tomorrow" into one timeline, so the next power on/off is computed across midnight too.

Pages are loaded with a plain `HttpClient` (the managed `SocketsHttpHandler` on both platforms: Cloudflare answers Android's own Java HTTP stack with 403). If Cloudflare blocks it anyway, the page is opened in an invisible WebView (WebView2, the Edge engine, on Windows; the system WebView on Android) and the JSON is taken from the DOM.

## Running

Requirements: Windows 10 1809+ / 11, .NET 10 SDK and the MAUI workload.

```powershell
dotnet workload install maui-windows
cd SvitloTray
dotnet run -f net10.0-windows10.0.19041.0
```

Or open `SvitloTray.csproj` in Visual Studio 2026 with the ".NET Multi-platform App UI development" workload and pick the **Windows Machine** profile.

If you have .NET 8 or 9, replace `net10.0` with `net8.0` / `net9.0` in `SvitloTray.csproj`. Visual Studio 2022 works for .NET 8.

A ready folder with the `.exe`:

```powershell
dotnet publish -f net10.0-windows10.0.19041.0 -c Release -p:RuntimeIdentifierOverride=win-x64
```

The project also targets Android, and restore looks at every target. To build for Windows without the Android workload installed, add `-p:TargetFrameworks=net10.0-windows10.0.19041.0` to the `dotnet run` / `dotnet publish` command (the release workflow does this).

Settings and the last loaded schedule are stored in `%AppData%\SvitloTray`.
Autostart uses the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\SvitloTray` key with the `--tray` argument: the app starts minimized.

## Android

The same app builds for Android 5.0+ (arm64 and x86_64 devices). What differs from Windows:

- There is no tray: instead there is a **home screen widget** (2×1, resizable): the state on a green/red/yellow card, when it changes and how long is left, e.g. "Світла немає / Увімкнуть о 11:30 / через 3 год 30 хв". Tapping it opens the app. Add it like any widget: long press on the home screen → Widgets → Світло.
- The desktop widget, autostart and start minimized options are hidden.
- Warnings before a change and schedule change notices are Android notifications. On Android 13+ the app asks for permission the first time its window opens.
- The back button closes the settings, and otherwise sends the app to the background instead of closing it. Android may stop a background app (especially with battery optimization on); updates and warnings come only while the app runs.

How the widget stays current: launchers update a widget every 30 minutes at most, so the widget schedules its own updates at the next minute (for the countdown), at the moment of the next change and at midnight, and again after the clock or the time zone changes. These alarms do not wake a sleeping phone: the widget catches up when the screen turns on. Each update also starts the app in the background if Android has stopped it, so the schedule is reloaded from the site and the warnings keep coming while a widget is on the home screen.
Exact alarms need the `USE_EXACT_ALARM` permission (Android 13+, granted at install; `SCHEDULE_EXACT_ALARM` on Android 12). Without it the widget drops the countdown line, since its updates may then be up to 10 minutes late. Google Play allows `USE_EXACT_ALARM` only for alarm and calendar apps, so it would have to be reviewed before publishing there; installing the APK directly is not affected.

Requirements: .NET 10 SDK, the `maui-android` workload, Android SDK platform 36 and a JDK. Visual Studio's ".NET Multi-platform App UI development" workload installs all of them; otherwise point the build at them with `-p:AndroidSdkDirectory=… -p:JavaSdkDirectory=…`.

```powershell
dotnet workload install maui-android
dotnet publish -f net10.0-android -c Release -o publish/android
```

This produces `publish/android/ua.svitlo.tray-Signed.apk`: copy it to the phone and open it (Android asks to allow installing apps from this source).
The APK is signed with the local debug key of the machine that built it. Android installs an update over the old version only if both are signed with the same key; otherwise uninstall the old version first (this resets the settings).

To run on a connected phone (USB debugging on) or an emulator: `dotnet build -t:Run -f net10.0-android`, or pick an Android device in Visual Studio.

Settings and the last loaded schedule are stored in the app's private storage.

## Structure

```
Core/                     logic without UI
  EnergyUaClient.cs       site URLs, HttpClient + browser fallback
  EnergyUaParser.cs       extracting JSON from HTML
  ScheduleCalculator.cs   getSegments() port, today+tomorrow timeline, forecast
  ScheduleService.cs      refresh every 15 min and right after a change, notifications
  Settings.cs             address/queue/link/language, stored in %AppData%
  Format.cs               texts: "in 1 h 25 min", "tomorrow at 08:30", icon digits
  Localization.cs         Ukrainian and English strings, current language
Services/                 glue between the tray, the window and the service
Views/                    MAUI windows (C# without XAML), address picker, schedule bar
  WidgetPage.cs           compact desktop status widget
Platforms/Windows/
  NativeTrayIcon.cs       Win32 tray icon (Shell_NotifyIcon), menu, notifications
  TrayIconRenderer.cs     drawing the icon with digits (System.Drawing)
  WindowsHost.cs          close button → tray, single instance, autostart
Platforms/Android/
  MainActivity.cs         app entry point (activity), MainApplication.cs
  AndroidTrayService.cs   the tray's stand-in: warnings as notifications, keeps the widget in sync
  PowerWidget.cs          home screen widget: drawing and its own update schedule
  Resources/              widget layout, backgrounds and picker texts, dark theme color
Resources/AppIcon/        Android launcher icon and splash screen
```

## Other regions

In the "By energy-ua.info link" mode you can paste any `https://<region>.energy-ua.info/grafik/…` or `…/cherga/…` link, e.g. for Kyiv or Lviv. The "By address" mode searches the Chernihiv region by default.
