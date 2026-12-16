using Screenbox.Core.Enums;
using Screenbox.Core.Services;
using Windows.Media;

namespace Screenbox.Core.Contexts;

/// <summary>
/// Observable state holder for audio and media stream playback state, volume and volume boost,
/// repeat mode, subtitle language preferences, and playback position persistence and resume.
/// </summary>
public sealed partial class PlaybackSettingsContext : SettingsContextBase<PlaybackSettingsContext>
{
    private const string PersistentVolumeKey = "Values/Volume";
    private const string MaxVolumeKey = "Values/MaxVolume";
    private const string PersistentRepeatModeKey = "Values/RepeatMode";
    private const string PersistentSubtitleLanguageKey = "Values/SubtitleLanguage";
    private const string PersistPlaybackPositionKey = "Privacy/PersistPlaybackPosition";
    private const string RestorePlaybackPositionKey = "General/RestorePlaybackPosition";
    private const string PreferredOnlineSubtitleLanguageKey = "Subtitles/PreferredOnlineLanguage";
    private const string OpenSubtitlesApiKeySettingKey = "Subtitles/OpenSubtitlesApiKey";
    private const string OpenSubtitlesUsernameKey = "Subtitles/OpenSubtitlesUsername";
    private const string OpenSubtitlesPasswordKey = "Subtitles/OpenSubtitlesPassword";
    private const string SubDlApiKeySettingKey = "Subtitles/SubDlApiKey";
    private const string SubtitleTextSizeKey = "Subtitles/TextSize";
    private const string SubtitleStyleKey = "Subtitles/Style";

    public int Volume
    {
        get => Get(PersistentVolumeKey, 100);
        set => Set(PersistentVolumeKey, value);
    }

    public int MaxVolume
    {
        get => Get(MaxVolumeKey, 200);
        set => Set(MaxVolumeKey, value);
    }

    public MediaPlaybackAutoRepeatMode RepeatMode
    {
        get => Get(PersistentRepeatModeKey, MediaPlaybackAutoRepeatMode.None);
        set => Set(PersistentRepeatModeKey, value);
    }

    public string SubtitleLanguage
    {
        get => Get(PersistentSubtitleLanguageKey, string.Empty);
        set => Set(PersistentSubtitleLanguageKey, value);
    }

    public bool PersistPlaybackPosition
    {
        get => Get(PersistPlaybackPositionKey, true);
        set => Set(PersistPlaybackPositionKey, value);
    }

    public bool RestorePlaybackPosition
    {
        get => Get(RestorePlaybackPositionKey, true);
        set => Set(RestorePlaybackPositionKey, value);
    }

    public string PreferredOnlineSubtitleLanguage
    {
        get => Get(PreferredOnlineSubtitleLanguageKey, "en");
        set => Set(PreferredOnlineSubtitleLanguageKey, value);
    }

    public string OpenSubtitlesApiKey
    {
        get => Get(OpenSubtitlesApiKeySettingKey, string.Empty);
        set => Set(OpenSubtitlesApiKeySettingKey, value);
    }

    public string OpenSubtitlesUsername
    {
        get => Get(OpenSubtitlesUsernameKey, string.Empty);
        set => Set(OpenSubtitlesUsernameKey, value);
    }

    public string OpenSubtitlesPassword
    {
        get => Get(OpenSubtitlesPasswordKey, string.Empty);
        set => Set(OpenSubtitlesPasswordKey, value);
    }

    public string SubDlApiKey
    {
        get => Get(SubDlApiKeySettingKey, string.Empty);
        set => Set(SubDlApiKeySettingKey, value);
    }

    public SubtitleTextSizeOption SubtitleTextSize
    {
        get => Get(SubtitleTextSizeKey, SubtitleTextSizeOption.Normal);
        set => Set(SubtitleTextSizeKey, value);
    }

    public SubtitleStyleOption SubtitleStyle
    {
        get => Get(SubtitleStyleKey, SubtitleStyleOption.Default);
        set => Set(SubtitleStyleKey, value);
    }

    public PlaybackSettingsContext(ISettingsStorage storage) : base(storage)
    {
    }
}
