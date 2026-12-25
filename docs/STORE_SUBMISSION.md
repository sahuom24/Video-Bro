# Publishing Video Bro to Microsoft Store

This guide covers packaging and submitting **Video Bro** (`ARM64` + `x64`) to Microsoft Partner Center.

## Pre-Submission Readiness (Already Completed)
- **Privacy Policy**: [`PRIVACY.md`](../PRIVACY.md) is published in the repository and linked from **Settings -> About -> Privacy Policy**.
- **License & Attribution**: GPLv3 [`LICENSE`](../LICENSE) and Screenbox third-party notices [`NOTICE.md`](../NOTICE.md) are intact and linked in Settings.
- **Store Listing Draft**: [`Screenbox/Strings/en-US/STORE.md`](../Screenbox/Strings/en-US/STORE.md) holds the Store title, description, and feature highlights.
- **App Icons & Tiles**: Custom **Video Bro** icons across all required Windows scales and unplated taskbar sizes reside under [`Screenbox/Assets/`](../Screenbox/Assets/).
- **Capabilities**: `Screenbox/Package.appxmanifest` declares `internetClient` for online subtitle providers and HTTP/HLS network streams, `videosLibrary`, `musicLibrary`, and file-type associations.

## Step 1: Register & Reserve Name in Partner Center
1. Sign in to [Microsoft Partner Center](https://partner.microsoft.com/) (one-time individual developer registration, no recurring fee).
2. Under **Apps and games -> New product -> MSIX or PWA app**, reserve the display name **Video Bro** (or pick an available variation if already taken).
3. Under **Product Management -> Product Identity**, note your assigned:
   - `Package/Identity/@Name`
   - `Package/Identity/@Publisher`
   - `Package/Properties/PublisherDisplayName`

## Step 2: Associate Package Identity & Increment Version
In Visual Studio 2026:
1. Right-click the `Screenbox` project -> **Publish -> Associate App with the Store...**, OR update `<Identity Name="..." Publisher="..." Version="X.Y.Z.0" />` in [`Screenbox/Package.appxmanifest`](../Screenbox/Package.appxmanifest) to match Partner Center.
2. Always keep **Revision = `0`** (`Major.Minor.Build.0`), which Partner Center requires for Store MSIX bundles.

## Step 3: Build Multi-Architecture `.msixupload` Bundle (`arm64` + `x64`)
Option A — **Visual Studio UI** (Recommended for Store upload):
1. Right-click `Screenbox` -> **Publish -> Create App Packages...**
2. Select **Microsoft Store** -> choose **ARM64** and **x64** Release configurations (keep **Include full PDB symbol files** checked so Partner Center captures crash stacks).
3. Upload the generated `.msixupload` file to Partner Center under **Packages**.

Option B — **Command-Line Release Build**:
```powershell
& "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\arm64\MSBuild.exe" Screenbox.slnx `
  -t:Restore,Rebuild -p:Configuration=Release -p:Platform=x64 `
  -p:AppxBundle=Always -p:AppxBundlePlatforms="arm64|x64" `
  -p:UapAppxPackageBuildMode=StoreUpload
```
*(Ensure `DOTNET_ROOT` and `DOTNET_ROOT_ARM64` point to `C:\Program Files\dotnet` before running NativeAOT builds.)*

## Step 4: Store Listing & Certification Notes
- **Age Rating**: Standard IARC questionnaire -> Utility / Media player (`All Ages`).
- **Notes for Certification**: State clearly: *"Video Bro is a local and network media player built on Screenbox (LibVLC). All playback and local files work offline; optional online subtitle search uses OpenSubtitles / public subtitle endpoints when triggered by the user."*
- **WACK Pre-Check**: Run **Windows App Certification Kit** before uploading to catch any API or manifest warnings locally.
