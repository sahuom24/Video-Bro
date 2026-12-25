using System;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;

namespace Screenbox.Core.ViewModels;

/// <summary>
/// Represents a single-media entry in Recent Media wrapping a canonical <see cref="MediaViewModel"/>
/// with recent-card-specific active/playing state and persisted resume progress.
/// </summary>
public sealed partial class RecentMediaItemViewModel : ObservableRecipient,
    IRecentItem,
    IMediaContainer,
    IMediaPlaybackState,
    IRecipient<QueuePlaybackStateChangedMessage>
{
    private TimeSpan _resumePosition;

    /// <inheritdoc/>
    public MediaViewModel Media { get; }

    /// <inheritdoc/>
    public string Name => Media.Name;

    /// <summary>
    /// Gets the cleaned title for cinema/card presentation.
    /// </summary>
    public string DisplayTitle => string.IsNullOrWhiteSpace(Media.DisplayTitle) ? Media.Name : Media.DisplayTitle;

    /// <summary>
    /// Gets an optional episode (`S05 E01`) or release badge for card overlay display.
    /// </summary>
    public string EpisodeOrYearBadge => Media.EpisodeOrYearBadge;

    /// <inheritdoc cref="IMediaPlaybackState.IsMediaActive"/>
    [ObservableProperty]
    public partial bool IsMediaActive { get; set; }

    /// <inheritdoc cref="IMediaPlaybackState.IsPlaying"/>
    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    /// <summary>
    /// Gets the clamped playback progress (0..100) for card progress indicators.
    /// </summary>
    [ObservableProperty]
    public partial double ResumeProgressPercent { get; set; }

    /// <summary>
    /// Gets a value indicating whether the card has meaningful saved resume progress.
    /// </summary>
    [ObservableProperty]
    public partial bool HasResumeProgress { get; set; }

    /// <summary>
    /// Gets the formatted resume/duration/quality caption displayed beneath <see cref="DisplayTitle"/>.
    /// </summary>
    [ObservableProperty]
    public partial string RecentSubtitle { get; set; } = string.Empty;

    public RecentMediaItemViewModel(MediaViewModel media, IMessenger? messenger = null)
        : base(messenger ?? WeakReferenceMessenger.Default)
    {
        ArgumentNullException.ThrowIfNull(media);
        Media = media;
        Media.PropertyChanged += MediaOnPropertyChanged;
        RefreshMetadata();

        Messenger.Register<QueuePlaybackStateChangedMessage>(this);

        var request = new QueuePlaybackStateRequestMessage();
        Messenger.Send(request);
        if (request.HasReceivedResponse)
        {
            UpdatePlaybackState(request.Response);
        }
    }

    public void Receive(QueuePlaybackStateChangedMessage message)
    {
        UpdatePlaybackState(message.State);
    }

    /// <summary>
    /// Updates saved resume progress displayed on this recent card.
    /// </summary>
    public void UpdateResumeProgress(TimeSpan position)
    {
        _resumePosition = position;
        RefreshMetadata();
    }

    private void MediaOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MediaViewModel.DisplayTitle) or nameof(MediaViewModel.EpisodeOrYearBadge))
        {
            OnPropertyChanged(e.PropertyName);
        }

        if (e.PropertyName is nameof(MediaViewModel.Duration) or nameof(MediaViewModel.Caption) or
            nameof(MediaViewModel.CardSubtitle) or nameof(MediaViewModel.MediaInfo))
        {
            RefreshMetadata();
        }
    }

    private void RefreshMetadata()
    {
        string? artistCaption = Media.MediaType == MediaPlaybackType.Music && !string.IsNullOrEmpty(Media.MediaInfo.MusicProperties.Artist)
            ? Media.MediaInfo.MusicProperties.Artist
            : null;
        MediaCardDisplayMetadata card = MediaCardMetadataHelper.BuildCardMetadata(
            Media.Name,
            Media.Source.Name,
            Media.MediaType,
            Media.Duration,
            _resumePosition,
            artistCaption);

        ResumeProgressPercent = card.ResumeProgressPercent;
        HasResumeProgress = card.HasResumeProgress;
        RecentSubtitle = string.IsNullOrWhiteSpace(card.CardSubtitle) ? Media.Caption : card.CardSubtitle;
    }

    private void UpdatePlaybackState(QueuePlaybackState state)
    {
        bool isActive = state.SessionId != Guid.Empty &&
                        state.CurrentItem is not null &&
                        (state.Origin is null || state.Origin.TrackItemsIndividually) &&
                        (ReferenceEquals(state.CurrentItem, Media) ||
                         (!string.IsNullOrEmpty(Media.Location) &&
                          string.Equals(
                              QueueOrigin.NormalizeLocation(state.CurrentItem.Location),
                              QueueOrigin.NormalizeLocation(Media.Location),
                              StringComparison.Ordinal)));
        IsMediaActive = isActive;
        IsPlaying = isActive && state.IsPlaying;
    }

    public override string ToString() => Media.ToString();
}
