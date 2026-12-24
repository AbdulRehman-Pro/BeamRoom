# Changelog

All notable changes to BeamRoom are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- Development workflow: work happens on `dev`, changes reach `main` through pull requests with required build checks.
- Manual stable releases from the Actions tab (or a `vX.Y.Z` tag), with generated release notes.
- Version numbers from the `VERSION` file. Test builds on the latest channel are numbered `X.Y.Z.<build>`.
- README screenshots of every TV screen.

### Changed
- Builds no longer run for documentation only changes.
- Pushes to `main` update the "Latest build" pre-release; stable releases are published only on request.

## [0.1.11] - 2026-12-22

First public preview.

### Added
- WinUI 3 receiver for meeting room TVs, unpackaged and self contained (.NET 10, Windows App SDK 1.8).
- Miracast receiving through the Windows `MiracastReceiver` API, with presenter takeover and an optional PIN.
- AirPlay receiving through a bundled, supervised UxPlay 1.74 build that needs no Apple Bonjour.
- TV screens: idle with room name and per device steps, connecting progress, PIN, presenter badge, connected with no picture, and an update notice.
- Settings overlay (`Ctrl + ,`) that saves to `appsettings.json` and applies right away.
- Per user installer with optional start with Windows, and portable zips for x64 and ARM64.
- Automatic updates from GitHub Releases with SHA256 verification, installed only when nobody is sharing.
- Connection and playback logs in `%LOCALAPPDATA%\BeamRoom\logs`.

[Unreleased]: https://github.com/AbdulRehman-Pro/BeamRoom/compare/latest...HEAD
[0.1.11]: https://github.com/AbdulRehman-Pro/BeamRoom/releases/tag/latest
