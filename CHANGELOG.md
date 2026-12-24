# Changelog

All notable changes to BeamRoom are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- On-screen buttons instead of shortcut hints: Settings and fullscreen on the idle screen, Cancel while connecting, Cancel request and PIN settings on the PIN screen, Reset room when no picture arrives, and an auto-hiding control bar (Stop sharing, Settings, fullscreen) while presenting. During AirPlay a small floating bar with Stop sharing appears above the video when the mouse moves.
- **Uninstall BeamRoom** button in Settings. After a confirmation it removes the app, AirPlay support, room settings, logs and the startup entry.

### Fixed
- Updates did not replace the bundled AirPlay files, so AirPlay kept failing after updating. The installer now always installs UxPlay on x64, deletes the previous bundle first, and closes running copies of BeamRoom and UxPlay before installing.
- BeamRoom did not reopen after an automatic update. It now starts the new version itself once the installer finishes.
- Two windows competed during AirPlay (the shared screen and BeamRoom's own screen). The AirPlay picture now stays on top of BeamRoom for the whole session, `Ctrl + Shift + D` works system wide so it can end AirPlay too, a Miracast presenter takes over from AirPlay, and updates wait until AirPlay sharing ends.
- Two copies of BeamRoom could run at the same time and fight over the Miracast and AirPlay ports. A second copy now closes right away.
- AirPlay crashed right after starting (status kept switching between ready and restarting, and iPhones and Macs could not see the room) because the bundled GStreamer was missing the `level` plugin. Also bundles `videofilter` (videoflip), `imagefreeze`, `pango`, `rtp` and `udp` for rotated video, cover art and RTP output.

- AirPlay crashed with an illegal instruction on many PCs because UxPlay was compiled for the build machine's CPU. It is now built for any x64 CPU.

### Changed
- The AirPlay engine is now **BeamRoom AirPlay** (`BeamRoomAirPlay.exe`, UxPlay renamed with its own version info). It runs inside a Windows job object, so it always closes together with BeamRoom and never leaves helper processes behind, it no longer runs from the install folder, and crashes no longer leave hidden Windows error reports holding files.
- The AirPlay status names the exact missing component when UxPlay reports one.
- AirPlay shows "ready" only after UxPlay has stayed up for 5 seconds. If it fails three times in a row, the status shows the reason (for example a busy port) and BeamRoom waits 5 minutes or until settings are saved before trying again.
- CI starts the bundled UxPlay and fails the build if it quits during startup.

## [0.2.0] - 2026-12-24

First stable release.

### Added
- WinUI 3 receiver for meeting room TVs, unpackaged and self contained (.NET 10, Windows App SDK 1.8).
- Miracast receiving through the Windows `MiracastReceiver` API, with presenter takeover and an optional PIN.
- AirPlay receiving through a bundled, supervised UxPlay 1.74 build that needs no Apple Bonjour.
- TV screens: idle with room name and per device steps, connecting progress, PIN, presenter badge, connected with no picture, and an update notice.
- Settings overlay (`Ctrl + ,`) that saves to `appsettings.json` and applies right away.
- Per user installer with optional start with Windows, and portable zips for x64 and ARM64.
- Automatic updates from GitHub Releases with SHA256 verification, installed only when nobody is sharing, on a `latest` or `stable` channel.
- Connection and playback logs in `%LOCALAPPDATA%\BeamRoom\logs`.
- Development workflow: work happens on `dev`, changes reach a protected `main` through pull requests with required build checks.
- Manual stable releases from the Actions tab (or a `vX.Y.Z` tag) with generated release notes, versioned from the `VERSION` file.

[Unreleased]: https://github.com/AbdulRehman-Pro/BeamRoom/compare/v0.2.0...HEAD
[0.2.0]: https://github.com/AbdulRehman-Pro/BeamRoom/releases/tag/v0.2.0
