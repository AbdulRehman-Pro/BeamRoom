<div align="center">

# BeamRoom

**Wireless screen sharing for meeting rooms. Any device, no apps to install.**

Turn any Windows PC connected to a TV into a reliable meeting room receiver for
iPhone, iPad, Mac, Windows and Android, using the casting features those devices already have.

[![Build](https://github.com/AbdulRehman-Pro/BeamRoom/actions/workflows/build.yml/badge.svg)](https://github.com/AbdulRehman-Pro/BeamRoom/actions/workflows/build.yml)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![WinUI](https://img.shields.io/badge/UI-WinUI%203-5C2D91)
![Status](https://img.shields.io/badge/status-early%20preview-orange)

<br>

<img src="assets/screenshots/idle.png" alt="BeamRoom idle screen on the meeting room TV, showing the room name and how to share from iPhone, Windows and Android" width="900">

</div>

---

## Why BeamRoom

Meeting rooms usually rely on the TV's built in casting or a third party mirroring app. In practice that means:

- Devices that **sometimes connect and sometimes do not**
- Sessions that **hang** in the middle of a presentation
- A TV that stays **stuck on one person's laptop**, so nobody else can share
- Every presenter needing a **different app** depending on their device

BeamRoom fixes this from the receiver side. A spare laptop or mini PC is connected to the TV over HDMI
and runs BeamRoom fullscreen. People share with the button they already know:

| Device | How to share | Protocol |
|---|---|---|
| iPhone, iPad | Control Center → **Screen Mirroring** → room name | AirPlay |
| Mac | Control Center → **Screen Mirroring** → room name | AirPlay |
| Windows laptop | Press **Win + K** → room name | Miracast |
| Samsung, Xiaomi, Oppo, Vivo, Huawei and other Miracast phones | **Smart View** / **Cast** / **Wireless display** → room name | Miracast |

> Google Pixel and stock Android phones only support Google Cast, which a Windows PC cannot receive.
> Those devices are not supported yet. See the [roadmap](#roadmap).

## Screenshots

What the meeting room TV shows at each step. Every screen is laid out at 1920×1080 and scales to any display.

<table>
  <tr>
    <td width="50%"><img src="assets/screenshots/connecting.png" alt="Connecting screen with progress steps"><br><b>Connecting</b><br>Progress from device found to the first picture, so the TV is never just black.</td>
    <td width="50%"><img src="assets/screenshots/pin.png" alt="PIN screen with an eight digit PIN"><br><b>PIN required</b><br>Optional PIN that Miracast presenters type before they appear.</td>
  </tr>
  <tr>
    <td width="50%"><img src="assets/screenshots/presenting.png" alt="A phone mirrored on the TV with a control bar to stop sharing"><br><b>Presenting</b><br>The live picture with a control bar (Stop sharing, Settings, fullscreen) that appears when the mouse moves and hides after a few seconds.</td>
    <td width="50%"><img src="assets/screenshots/no-picture.png" alt="Connected but no picture screen with three fixes"><br><b>Connected, no picture</b><br>Clear next steps instead of a blank TV when a device sends no video.</td>
  </tr>
  <tr>
    <td colspan="2"><img src="assets/screenshots/settings.png" alt="Settings screen with room, startup, sharing and update options"><br><b>Settings</b> (<code>Ctrl + ,</code>)<br>Room name, PIN, startup, AirPlay and update channel. Changes apply right away.</td>
  </tr>
</table>

## Features

- **Zero install for presenters.** Uses AirPlay and Miracast, built into almost every device.
- **One presenter at a time, with takeover.** A new presenter replaces the current one, so the TV never stays stuck.
- **On-screen buttons.** Stop sharing, Cancel, Reset room, Settings and fullscreen are one click away on the TV, including a floating Stop sharing bar above AirPlay video. No shortcuts to remember.
- **Self healing.** The AirPlay receiver is supervised and restarted automatically if it stops.
- **Optional PIN.** Show a PIN on the TV that Miracast presenters must enter before they appear.
- **Room branded idle screen.** Large room name, clock, per device instructions and live status on the TV.
- **Clear connection states.** Connecting progress, PIN prompt, presenter badge, and a helpful screen when a device connects but sends no picture.
- **In-app settings.** Press `Ctrl + ,` to change the room name, PIN, startup and update options. Changes apply right away.
- **Clean uninstall.** Settings includes an uninstall button that removes the app, AirPlay support, settings and logs.
- **Always on.** Keeps the TV laptop and display awake while running.
- **Automatic updates.** Checks GitHub for new versions, verifies the download, and installs it silently when nobody is presenting.
- **Connection logs.** Every connect, disconnect and failure is written to a daily log for troubleshooting.

## How it works

```mermaid
flowchart LR
    subgraph Presenters
        A[iPhone / iPad / Mac]
        W[Windows laptop]
        D[Miracast Android phone]
    end

    subgraph TV laptop running BeamRoom
        U[AirPlay listener<br/>UxPlay, supervised]
        M[Miracast listener<br/>Windows MiracastReceiver API]
        S[Session control<br/>takeover, stop, PIN]
        V[Fullscreen display]
    end

    A -- AirPlay --> U
    W -- Miracast --> M
    D -- Miracast --> M
    U --> S
    M --> S
    S --> V
    V -- HDMI --> TV[(Meeting room TV)]
```

| Component | Technology |
|---|---|
| App and UI | C#, .NET 10, WinUI 3 (Windows App SDK), unpackaged and self contained |
| Miracast | `Windows.Media.Miracast.MiracastReceiver`, the engine behind "Project to this PC" |
| AirPlay | [UxPlay](https://github.com/FDH2/UxPlay), an open source AirPlay mirroring server, run as a supervised process |
| Video | `MediaPlayerElement` with real time playback |
| CI | GitHub Actions builds x64 and ARM64 packages on every push |

## Getting started

### 1. Requirements for the TV laptop

- Windows 10 version 2004 or later, or Windows 11
- Miracast capable Wi-Fi and graphics drivers. Check with:

  ```bash
  netsh wlan show drivers
  ```

  `Wireless Display Supported` should be **Yes** for both the graphics driver and the Wi-Fi driver.
- The **Wireless Display** optional feature:
  Settings → System → Optional features → Add a feature → *Wireless Display*
- Recommended: an **Ethernet** connection to the office network, so the Wi-Fi card is free for Miracast phone connections.
- The network profile set to **Private**, so presenters on the same network can reach the receiver.

### 2. Install BeamRoom

Download the installer from the [Releases](https://github.com/AbdulRehman-Pro/BeamRoom/releases) page:

| Release | When to use it |
|---|---|
| Versioned releases (`v0.2.0`, ...), marked **Latest** | Stable versions for the meeting room |
| [**Latest build**](https://github.com/AbdulRehman-Pro/BeamRoom/releases/tag/latest) pre-release | Rebuilt after every merge into `main`, for testing |

1. Download `BeamRoom-Setup-<version>-x64.exe` (use `arm64` only on ARM laptops).
2. Run it. The installer is not code signed yet, so Windows SmartScreen may say *Windows protected your PC*. Choose **More info**, then **Run anyway**.
3. Keep **Start BeamRoom automatically when Windows starts** checked on the TV laptop.

The installer includes everything BeamRoom needs (.NET and the Windows App SDK), installs for the current Windows user (no administrator rights needed), adds Start menu shortcuts for the app and its room settings, and keeps your room settings when you upgrade.

**Portable option:** each release also has a `-portable.zip`. Extract it anywhere and run `BeamRoom.exe`, no install needed.

### 3. AirPlay for iPhone, iPad and Mac

AirPlay is built in. The x64 installer includes the open source [UxPlay](https://github.com/FDH2/UxPlay) receiver
(option **AirPlay support**, checked by default), and BeamRoom starts it automatically with the room name.
UxPlay 1.74 has its own device discovery, so Apple's Bonjour service is **not** needed.

The AirPlay engine runs as **BeamRoom AirPlay** (`BeamRoomAirPlay.exe`), a separate process that closes together with BeamRoom.
The first time it starts, Windows may ask whether **BeamRoom AirPlay** can use the network.
Choose **Allow** for **Private networks**. If iPhones still do not see the room, add the rule from an
administrator PowerShell:

```powershell
New-NetFirewallRule -DisplayName BeamRoom-AirPlay -Direction Inbound -Action Allow -Profile Private -Program $env:LOCALAPPDATA\Programs\BeamRoom\uxplay\bin\BeamRoomAirPlay.exe
```

AirPlay video opens fullscreen on the TV, on top of BeamRoom, and `Ctrl + Shift + D` still ends it. AirPlay is not bundled in ARM64 builds yet.

### 4. Name the room

Press **`Ctrl + ,`** on the TV laptop to open Settings, type the room name and choose **Save changes**. It applies right away.

Everything in Settings is stored in `appsettings.json` next to `BeamRoom.exe` (also reachable from **BeamRoom room settings** in the Start menu):

```json
{
  "RoomName": "Conference Room A",
  "RequirePin": false,
  "StartFullScreen": true,
  "KeepDisplayAwake": true,
  "AirPlay": {
    "Enabled": true,
    "UxPlayPath": "",
    "ExtraArgs": []
  },
  "Updates": {
    "Enabled": true,
    "Channel": "latest",
    "CheckIntervalHours": 6
  }
}
```

| Setting | Description |
|---|---|
| `RoomName` | Name shown in Win + K, Screen Mirroring and Smart View. Empty uses the PC name. |
| `RequirePin` | Require Miracast presenters to enter a PIN shown on the TV. |
| `StartFullScreen` | Open fullscreen on launch. |
| `KeepDisplayAwake` | Prevent sleep and display timeout while running. |
| `AirPlay.Enabled` | Run the AirPlay receiver. |
| `AirPlay.UxPlayPath` | Empty uses the bundled UxPlay. Set a full path to use another `uxplay.exe`. |
| `AirPlay.ExtraArgs` | UxPlay options. Empty uses `["-vs", "d3d11videosink", "-fs"]` (fullscreen on the TV). |
| `Updates.Enabled` | Install new versions automatically. |
| `Updates.Channel` | `latest` for every build, `stable` for versioned releases only. |
| `Updates.CheckIntervalHours` | How often to check for updates. |

> Close the built in Windows **Connect** app and any other casting receiver (for example AirDroid Cast) before running BeamRoom. Only one Miracast receiver can be active at a time.

### Automatic updates

BeamRoom keeps itself up to date:

1. About 30 seconds after starting, and then every few hours, it checks the GitHub releases of this repository.
2. When a newer version exists, it downloads the installer for the PC's architecture and checks it against the release's `SHA256SUMS.txt`. A file that does not match is never run.
3. It waits until nobody is presenting, then installs silently and restarts itself. The room settings are kept.

Press `Ctrl + Shift + U` on the TV laptop to check right away. The status bar shows the current version and update progress, and every step is written to the log.

```json
"Updates": {
  "Enabled": true,
  "Channel": "latest",
  "CheckIntervalHours": 6
}
```

| Channel | Installs |
|---|---|
| `latest` | Every build merged into `main` (good while testing) |
| `stable` | Only versioned releases such as `v1.0.0` (recommended once the room is in daily use) |

### Keyboard shortcuts (optional)

Everything below also has an on-screen button. The shortcuts are there for anyone who prefers a keyboard.

| Shortcut | Action |
|---|---|
| `F11` | Toggle fullscreen |
| `Esc` | Leave fullscreen |
| `Ctrl + Shift + D` | Stop sharing and free the TV |
| `Ctrl + Shift + U` | Check for updates now |
| `Ctrl + ,` | Open or close Settings |

## Troubleshooting

| Symptom | What to check |
|---|---|
| Room does not appear in Win + K | Wireless Display feature installed, network profile is Private, the Connect app is closed |
| Phones cannot find the room | Phone Wi-Fi is on, and the TV laptop's Wi-Fi adapter is enabled (Miracast for phones uses Wi-Fi Direct) |
| Connects but stutters | Use Ethernet on the TV laptop, move away from crowded 2.4 GHz Wi-Fi |
| iPhone does not see the room | AirPlay chip says ready, firewall allows **BeamRoom AirPlay** on Private networks, iPhone on the same network, Wi-Fi has no client isolation |
| Anything else | Logs are in `%LOCALAPPDATA%\BeamRoom\logs` |

## Building from source

Requirements: Windows 10/11, the [.NET 10 SDK](https://dotnet.microsoft.com/download), and optionally Visual Studio 2022 or later with the *WinUI application development* workload.

```bash
dotnet publish src/BeamRoom.App/BeamRoom.App.csproj -c Release -r win-x64 -p:Platform=x64 --self-contained true -o publish
```

To build the installer locally, install [Inno Setup](https://jrsoftware.org/isinfo.php), publish as above to `publish/BeamRoom-win-x64`, then run:

```bash
iscc /DAppVersion=0.1.0 /DArch=x64 installer\BeamRoom.iss
```

## Development workflow

| Step | What happens in GitHub Actions |
|---|---|
| Work on the `dev` branch (or a feature branch) | Every push is built and checked. Test builds are kept as workflow artifacts. |
| Open a pull request from `dev` to `main` | The same build must pass before the pull request can be merged. |
| Merge into `main` | Installers are published to the **Latest build** pre-release (the `latest` update channel). |
| Actions > Build > **Run workflow** on `main`, tick **release** | A stable release `vX.Y.Z` is published with generated notes (the `stable` update channel). |

Version numbers come from the [`VERSION`](VERSION) file. A release uses it as is (for example `0.2.0`), and
test builds add the run number (`0.2.0.42`), so test builds always count as newer than the last release.
After a release, bump `VERSION` to the next version on `dev`. Changes are listed in [CHANGELOG.md](CHANGELOG.md).
Documentation only changes do not trigger a build.

## Project structure

```text
BeamRoom/
├── .github/workflows/build.yml   CI checks, installers, Latest build and releases
├── VERSION                       Next release version
├── CHANGELOG.md
├── assets/screenshots/           README screenshots
├── build/uxplay/                 UxPlay build and packaging script
├── installer/BeamRoom.iss        Windows installer (Inno Setup)
├── BeamRoom.sln
└── src/BeamRoom.App/
    ├── App.xaml(.cs)             App entry, global error logging
    ├── MainWindow.xaml(.cs)      TV screens, video surface, shortcuts
    ├── Views/
    │   ├── SettingsView.xaml     Settings overlay (Ctrl + ,)
    │   └── BrandHeader.xaml      Shared logo header
    ├── appsettings.json          Room configuration
    └── Services/
        ├── MiracastService.cs    Miracast receiver, takeover, PIN
        ├── AirPlayService.cs     UxPlay supervisor with restart back off
        ├── UpdateService.cs      Auto update from GitHub Releases
        ├── StartupManager.cs     Start with Windows
        ├── AppSettings.cs        Settings loading with safe defaults
        ├── PowerManager.cs       Keep awake
        └── Log.cs                Daily file logs
```

## Roadmap

- [x] Miracast receiver with takeover and PIN
- [x] Supervised AirPlay receiver
- [x] Idle screen, shortcuts, logs, CI builds
- [x] Windows installer with auto start
- [x] Automatic updates with checksum verification
- [x] Designed TV screens and in-app settings
- [ ] Code signed installer (removes the SmartScreen warning)
- [ ] Session awareness for AirPlay (show presenter, hide idle screen while Apple devices present)
- [ ] Idle timeout for frozen sessions and auto start at Windows sign in
- [ ] Browser based sharing for laptops (WebRTC) as a fallback when Miracast is unavailable
- [ ] Support for Google Cast only Android phones
- [ ] Split screen for two to four presenters
- [ ] Multi room management

## Acknowledgements

- [UxPlay](https://github.com/FDH2/UxPlay) for the open source AirPlay mirroring server. UxPlay is licensed under GPL 3.0. BeamRoom ships it as a separate program in its `uxplay` folder, together with its license, the exact source commit and notices for the GStreamer and FFmpeg libraries it uses.
- Microsoft Windows App SDK and the Miracast receiver APIs.

AirPlay, iPhone, iPad and Mac are trademarks of Apple Inc. Miracast is a trademark of the Wi-Fi Alliance. BeamRoom is not affiliated with either.
