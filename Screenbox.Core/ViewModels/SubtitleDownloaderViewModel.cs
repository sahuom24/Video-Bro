using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models.Subtitles;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.Services.Subtitles;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Core.ViewModels;

/// <summary>
/// ViewModel powering the in-player online subtitle search, filter, and one-click download workflow.
/// </summary>
public sealed partial class SubtitleDownloaderViewModel : ObservableRecipient
{
    private readonly IOnlineSubtitleService _onlineSubtitleService;
    private readonly IFilesService _filesService;
    private readonly PlayerContext _playerContext;
    private readonly PlayQueueContext _playQueueContext;
    private readonly PlaybackSettingsContext _playbackSettings;
    private readonly DispatcherQueue? _dispatcherQueue;

    private MediaViewModel? _currentMedia;
    private IStorageFile? _currentSourceFile;
    private string? _currentMediaLocation;
    private string? _currentHash;
    private long? _currentFileSize;
    private string _initialParsedTitle = string.Empty;
    private CancellationTokenSource? _searchCts;

    public ObservableCollection<OnlineSubtitleResult> Results { get; } = [];

    public IReadOnlyList<SubtitleLanguageOption> LanguageOptions => SubtitleLanguageHelper.CommonLanguages;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    public partial string SearchTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SearchYearText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SearchSeasonText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SearchEpisodeText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedLanguageIndex))]
    public partial string SelectedLanguageCode { get; set; } = "en";

    /// <summary>
    /// Gets or sets the zero-based index into <see cref="LanguageOptions"/> for AOT-safe ComboBox selection.
    /// </summary>
    public int SelectedLanguageIndex
    {
        get => SubtitleLanguageHelper.FindCommonLanguageIndex(SelectedLanguageCode);
        set
        {
            if (value >= 0 && value < LanguageOptions.Count)
            {
                string nextCode = LanguageOptions[value].Code;
                if (!string.Equals(SelectedLanguageCode, nextCode, StringComparison.Ordinal))
                {
                    SelectedLanguageCode = nextCode;
                }
            }
        }
    }

    [ObservableProperty]
    public partial string OriginalFileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetectedHashDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasDetectedHash { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadAndUseCommand))]
    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadAndUseCommand))]
    public partial bool IsDownloading { get; set; }

    [ObservableProperty]
    public partial bool HasSearched { get; set; }

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasProviderWarnings { get; set; }

    [ObservableProperty]
    public partial string ProviderWarningMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int ResultCount { get; set; }

    [ObservableProperty]
    public partial bool HasResults { get; set; }

    [ObservableProperty]
    public partial string QueriedProvidersDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? DownloadingSubtitleId { get; set; }

    [ObservableProperty]
    public partial string? LastDownloadedFileName { get; set; }

    [ObservableProperty]
    public partial bool LastDownloadSavedNextToVideo { get; set; }

    [ObservableProperty]
    public partial bool DownloadSucceeded { get; set; }

    public SubtitleDownloaderViewModel(
        IOnlineSubtitleService onlineSubtitleService,
        IFilesService filesService,
        PlayerContext playerContext,
        PlayQueueContext playQueueContext,
        PlaybackSettingsContext playbackSettings)
    {
        _onlineSubtitleService = onlineSubtitleService;
        _filesService = filesService;
        _playerContext = playerContext;
        _playQueueContext = playQueueContext;
        _playbackSettings = playbackSettings;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        SelectedLanguageCode = string.IsNullOrWhiteSpace(playbackSettings.PreferredOnlineSubtitleLanguage)
            ? "en"
            : playbackSettings.PreferredOnlineSubtitleLanguage;
    }

    private Task RunOnUiAsync(Action action)
    {
        if (_dispatcherQueue is null || _dispatcherQueue.HasThreadAccess)
        {
            action();
            return Task.CompletedTask;
        }

        var tcs = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool enqueued = _dispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                action();
                tcs.TrySetResult(null);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });

        if (!enqueued)
        {
            action();
            return Task.CompletedTask;
        }

        return tcs.Task;
    }

    partial void OnSelectedLanguageCodeChanged(string value)
    {
        string normalized = string.IsNullOrWhiteSpace(value) ? "en" : value.Trim();
        _playbackSettings.PreferredOnlineSubtitleLanguage = normalized;
    }

    /// <summary>
    /// Prepares search metadata from the currently active media item and triggers an initial search.
    /// </summary>
    public async Task InitializeForCurrentMediaAsync()
    {
        try
        {
            CancelPendingSearch();

            _currentMedia = _playQueueContext.CurrentItem?.Media;
            _currentMediaLocation = _currentMedia?.Location;
            _currentSourceFile = null;
            if (_currentMedia?.Source is IFileMediaSource fileSource)
            {
                _currentSourceFile = await _filesService.ResolveFileAsync(fileSource);
            }

            string preferredLang = string.IsNullOrWhiteSpace(_playbackSettings.PreferredOnlineSubtitleLanguage)
                ? "en"
                : _playbackSettings.PreferredOnlineSubtitleLanguage;

            SubtitleSearchQuery query = await _onlineSubtitleService.BuildQueryForMediaAsync(_currentMedia, preferredLang);
            _currentHash = query.OpenSubtitlesHash;
            _currentFileSize = query.FileSizeBytes;
            _initialParsedTitle = query.Title;

            bool shouldSearch = false;
            await RunOnUiAsync(() =>
            {
                SelectedLanguageCode = preferredLang;
                SearchTitle = query.Title;
                SearchYearText = query.Year?.ToString() ?? string.Empty;
                SearchSeasonText = query.Season?.ToString() ?? string.Empty;
                SearchEpisodeText = query.Episode?.ToString() ?? string.Empty;
                OriginalFileName = query.OriginalFileName ?? _currentMedia?.Name ?? string.Empty;
                DetectedHashDisplay = query.OpenSubtitlesHash ?? string.Empty;
                HasDetectedHash = !string.IsNullOrEmpty(query.OpenSubtitlesHash);

                Results.Clear();
                ResultCount = 0;
                HasResults = false;
                HasSearched = false;
                HasError = false;
                ErrorMessage = string.Empty;
                HasProviderWarnings = false;
                ProviderWarningMessage = string.Empty;
                QueriedProvidersDisplay = string.Empty;
                DownloadingSubtitleId = null;
                DownloadSucceeded = false;
                shouldSearch = !string.IsNullOrWhiteSpace(SearchTitle) || HasDetectedHash;
            });

            if (shouldSearch)
            {
                await SearchAsync();
            }
        }
        catch (Exception ex)
        {
            await RunOnUiAsync(() =>
            {
                HasError = true;
                ErrorMessage = ex.Message;
                IsSearching = false;
            });
        }
    }

    public void CancelPendingSearch()
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
    }

    private bool CanSearch() => !IsDownloading && (!string.IsNullOrWhiteSpace(SearchTitle) || HasDetectedHash);

    private bool CanDownload(OnlineSubtitleResult? result) => result is not null && !IsDownloading;

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchAsync()
    {
        CancelPendingSearch();
        var cts = new CancellationTokenSource();
        _searchCts = cts;

        IsSearching = true;
        HasError = false;
        ErrorMessage = string.Empty;
        HasProviderWarnings = false;
        ProviderWarningMessage = string.Empty;
        DownloadSucceeded = false;

        try
        {
            string trimmedTitle = SearchTitle.Trim();
            bool titleMatchesDetected = string.Equals(trimmedTitle, _initialParsedTitle.Trim(), StringComparison.OrdinalIgnoreCase);

            int? year = int.TryParse(SearchYearText.Trim(), out int parsedYear) && parsedYear is >= 1900 and <= 2100
                ? parsedYear
                : null;
            int? season = int.TryParse(SearchSeasonText.Trim(), out int parsedSeason) && parsedSeason > 0
                ? parsedSeason
                : null;
            int? episode = int.TryParse(SearchEpisodeText.Trim(), out int parsedEpisode) && parsedEpisode > 0
                ? parsedEpisode
                : null;

            SubtitleSearchQuery query = new()
            {
                Title = trimmedTitle,
                Year = year,
                Season = season,
                Episode = episode,
                OpenSubtitlesHash = titleMatchesDetected ? _currentHash : null,
                FileSizeBytes = titleMatchesDetected ? _currentFileSize : null,
                OriginalFileName = !string.IsNullOrWhiteSpace(OriginalFileName)
                    ? OriginalFileName
                    : Path.GetFileName(_currentMediaLocation ?? string.Empty),
                Languages = SubtitleLanguageHelper.ParsePreferredLanguages(SelectedLanguageCode)
            };

            SubtitleSearchOutcome outcome = await _onlineSubtitleService.SearchAsync(query, cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            await RunOnUiAsync(() =>
            {
                Results.Clear();
                foreach (OnlineSubtitleResult item in outcome.Results)
                {
                    Results.Add(item);
                }

                ResultCount = Results.Count;
                HasResults = ResultCount > 0;
                HasSearched = true;
                QueriedProvidersDisplay = string.Join(", ", outcome.QueriedProviders);

                if (outcome.Results.Count == 0 && outcome.ProviderErrors.Count > 0)
                {
                    HasProviderWarnings = true;
                    ProviderWarningMessage = string.Join(" • ", outcome.ProviderErrors);
                }
            });
        }
        catch (OperationCanceledException)
        {
            // Ignore superseded search requests.
        }
        catch (Exception ex)
        {
            await RunOnUiAsync(() =>
            {
                HasError = true;
                ErrorMessage = ex.Message;
            });
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts))
            {
                await RunOnUiAsync(() => IsSearching = false);
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanDownload))]
    public async Task<bool> DownloadAndUseAsync(OnlineSubtitleResult? result)
    {
        if (result is null || IsDownloading)
        {
            return false;
        }

        IsDownloading = true;
        DownloadingSubtitleId = result.SubtitleId;
        HasError = false;
        ErrorMessage = string.Empty;
        DownloadSucceeded = false;

        try
        {
            SubtitleDownloadOutcome outcome = await _onlineSubtitleService.DownloadAndSaveAsync(
                result,
                _currentSourceFile,
                _currentMediaLocation,
                _currentHash);

            await RunOnUiAsync(() =>
            {
                ISubtitleTrackList? tracks = _playerContext.MediaPlayer?.PlaybackItem?.SubtitleTracks;
                tracks?.AddExternalSubtitle(outcome.File, true);

                LastDownloadedFileName = outcome.File.Name;
                LastDownloadSavedNextToVideo = outcome.SavedNextToVideo;
                DownloadSucceeded = true;

                Messenger.Send(new NotificationMessage(
                    NotificationLevel.Success,
                    NotificationKind.SubtitleAdded,
                    message: outcome.File.Name));
            });

            return true;
        }
        catch (Exception ex)
        {
            await RunOnUiAsync(() =>
            {
                HasError = true;
                ErrorMessage = ex.Message;
                Messenger.Send(new NotificationMessage(
                    NotificationLevel.Error,
                    NotificationKind.SubtitleLoadFailed,
                    message: ex.Message));
            });
            return false;
        }
        finally
        {
            await RunOnUiAsync(() =>
            {
                IsDownloading = false;
                DownloadingSubtitleId = null;
            });
        }
    }
}
