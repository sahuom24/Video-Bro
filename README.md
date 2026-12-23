# Video Bro

> **100% free, zero-ads Windows PC & ARM64 video player** with YouTube-style clean UI, 1-click Pop-Up (PiP) mode, all-format LibVLC playback, and built-in online subtitle search, download, cache, and real-time sync.

Built on the open-source [Screenbox](https://github.com/huynhsontung/Screenbox) media player by Tung Huynh under the **GNU General Public License v3.0 (GPLv3)**. See [LICENSE](LICENSE) and [NOTICE.md](NOTICE.md) for license and third-party notices.

## Key Features

- **In-App Online Subtitle Downloader**: Open **Audio & Captions → Download subtitles...** while watching any video without stopping playback.
  - Computes the 64-bit OpenSubtitles media hash (`file size + first 64 KB + last 64 KB`) and parses movie/episode metadata (`Title`, `Year`, `Season`, `Episode`) into editable search fields.
  - Works out of the box with no-account public providers (`OpenSubtitles Public`, `OpenSubtitles Direct` + IMDb ID lookup) plus optional user-configured `OpenSubtitles API` credentials and `SubDL API` key in **Settings**.
  - Extracts `.srt`, `.vtt`, `.ass`, `.gz`, and `.zip` payloads, loads them immediately into LibVLC, and saves beside the video (with automatic UWP-sandbox fallback to `ApplicationData.Current.LocalFolder\SubtitlesCache` and auto-reload on reopen).
- **Real-Time Subtitle Sync & Styling**: Quick **`-0.5s`**, **`+0.5s`**, and **`Reset (0ms)`** controls (`±10s` range), keyboard shortcuts (**`G`** `-0.5s`, **`H`** `+0.5s`, **`Shift+G`** `0ms`), and customizable subtitle size (`Small`, `Normal`, `Large`, `Extra large`) and appearance (`White`, `Yellow`, dark box presets).
- **1-Click Pop-Up (PiP) Mini Window**: Prominent PiP button right beside Fullscreen (`Ctrl+M`) featuring compact hover controls (Play/Pause, `-10s` / `+10s`, interactive mini seekbar, volume/mute, Back to full window) while rendering subtitles cleanly inside the floating window.
- **Smooth Seeking & Player Quality of Life**: Instant seekbar clicking/scrubbing with tabular hover timestamp + chapter tooltips, per-video auto-resume, quick speed presets (`0.5×`, `0.75×`, `1×`, `1.25×`, `1.5×`, `2×` + custom slider), audio boost up to `200%`, mouse-wheel volume (`Ctrl+Wheel` and seekbar scroll to seek), and aspect-ratio cycling (**`Z`**).

## Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Space` / `K` | Play / Pause |
| `J` / `L` or `Left` / `Right` | Rewind / Forward |
| `G` / `H` / `Shift+G` | Subtitle sync `-0.5s` / `+0.5s` / `Reset (0ms)` |
| `Ctrl+M` | Toggle 1-click Pop-Up (PiP) mode |
| `F` / `F11` | Toggle Fullscreen |
| `Z` | Cycle Aspect Ratio / Crop (`Fit`, `Fill`, `16:9`, `21:9`, `4:3`) |
| `Shift+<` / `Shift+>` | Decrease / Increase playback speed |
| `Mouse Wheel` / `Ctrl+Wheel` | Volume / Seek playback |

## Building & Testing (`arm64` & `x64`)

Prerequisites:
- Windows 10/11 SDK (`10.0.26100.0`)
- Visual Studio 2026 (v18) / VS Build Tools 2026 with **Universal Windows Platform (UWP)** workload (`ARM64` & `x64` C++ build tools)
- .NET 11 SDK

```powershell
# Run Screenbox.Core unit tests
dotnet run --project Screenbox.Core.Tests\Screenbox.Core.Tests.csproj -c Release

# Build dual-architecture sideload MSIX bundle (arm64 + x64) with Visual Studio 2026 MSBuild
MSBuild.exe Screenbox\Screenbox.csproj `
  /p:Configuration=Release `
  /p:Platform=arm64 `
  /p:GenerateAppxPackageOnBuild=true `
  /p:AppxBundle=Always `
  /p:AppxBundlePlatforms="arm64|x64" `
  /p:UapAppxPackageBuildMode=SideloadOnly
```

## Installing Sideload Bundle

Double-click [`scripts\Install-VideoBro.cmd`](scripts/Install-VideoBro.cmd) (or copy it alongside the built `.msixbundle` in `AppPackages\Screenbox_1.0.0.0_Test\` and double-click it). It bypasses restrictive PowerShell execution policies, trusts the test code-signing certificate once via UAC (`LocalMachine\TrustedPeople`), and installs the matching ARM64/x64 package without legacy developer-license prompts.

