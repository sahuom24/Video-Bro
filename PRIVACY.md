# Video Bro - Privacy Policy

Video Bro is 100% free, open-source software (GPLv3), built on Screenbox. It contains no advertisements, no subscriptions, and no user tracking or behavioral profiling.

## Local Data Stored on Your Device
All media playback history, resume timestamps, playlists, subtitle timing preferences, and cached subtitle files remain strictly local on your device inside the app's private storage (`LocalFolder`, `LocalCacheFolder`, and the local SQLite database).

## Online Subtitle Search
Online subtitle search is strictly optional and only contacts external subtitle providers when you explicitly trigger a subtitle search inside the player. When you search for subtitles:
- The app computes an anonymous 64-bit OpenSubtitles media hash locally from file size and first/last 64 KB chunks (for supported local files) or uses the parsed video title/episode query and your chosen subtitle language.
- If you configure optional third-party API keys or credentials (OpenSubtitles / SubDL) in **Settings**, those credentials are stored locally on your device and sent only to the corresponding provider API.

## Crash Diagnostics
To identify bugs and crashes, exception diagnostics (stack traces, exception messages, Windows version, and device architecture/model) may be reported through the crash logging pipeline described in Screenbox's open-source codebase. No personal media library listings or watched filenames are collected for marketing or sold to third parties.

Source code is publicly auditable at: https://github.com/sahuom24/Video-Bro
