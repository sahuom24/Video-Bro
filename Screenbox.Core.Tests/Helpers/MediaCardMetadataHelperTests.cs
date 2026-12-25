using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.Helpers;

public class MediaCardMetadataHelperTests
{
    [Test]
    public async Task BuildCardMetadata_ParsesTvReleaseTitleBadgeQualityAndResume()
    {
        const string fileName = "Silicon.Valley.S05E01.Grow.Fast.or.Die.Slow.1080p.AMZN.WEB-DL.DD.5.1.H.265-SiGMA.mkv";
        TimeSpan duration = TimeSpan.FromMinutes(31) + TimeSpan.FromSeconds(58);
        TimeSpan resume = TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(59);

        MediaCardDisplayMetadata metadata = MediaCardMetadataHelper.BuildCardMetadata(
            fileName,
            fileName,
            MediaPlaybackType.Video,
            duration,
            resume);

        await Assert.That(metadata.DisplayTitle).IsEqualTo("Silicon Valley");
        await Assert.That(metadata.EpisodeOrYearBadge).IsEqualTo("S05 E01");
        await Assert.That(metadata.QualitySummary).IsEqualTo("1080p · H.265");
        await Assert.That(metadata.HasResumeProgress).IsTrue();
        await Assert.That(metadata.ResumeProgressPercent).IsGreaterThanOrEqualTo(49.0);
        await Assert.That(metadata.ResumeProgressPercent).IsLessThanOrEqualTo(51.0);
        await Assert.That(metadata.CardSubtitle).IsEqualTo("15:59 / 31:58 · 1080p · H.265");
    }

    [Test]
    public async Task BuildCardMetadata_ParsesMovieTitleYearAnd4KHdrAv1Tags()
    {
        const string fileName = "Inception.2010.2160p.DoVi.AV1.mkv";
        MediaCardDisplayMetadata metadata = MediaCardMetadataHelper.BuildCardMetadata(
            fileName,
            fileName,
            MediaPlaybackType.Video,
            TimeSpan.FromMinutes(148));

        await Assert.That(metadata.DisplayTitle).IsEqualTo("Inception");
        await Assert.That(metadata.EpisodeOrYearBadge).IsEqualTo("2010");
        await Assert.That(metadata.QualitySummary).IsEqualTo("4K · Dolby Vision · AV1");
        await Assert.That(metadata.HasResumeProgress).IsFalse();
    }

    [Test]
    public async Task ComputeResumeProgress_HandlesThresholdsAndClamping()
    {
        (double tooEarlyPercent, bool tooEarlyHas) =
            MediaCardMetadataHelper.ComputeResumeProgress(TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(20));
        await Assert.That(tooEarlyHas).IsFalse();
        await Assert.That(tooEarlyPercent).IsEqualTo(0);

        (double completedPercent, bool completedHas) =
            MediaCardMetadataHelper.ComputeResumeProgress(TimeSpan.FromSeconds(99), TimeSpan.FromSeconds(100));
        await Assert.That(completedHas).IsFalse();
        await Assert.That(completedPercent).IsEqualTo(0);

        (double tinyPercent, bool tinyHas) =
            MediaCardMetadataHelper.ComputeResumeProgress(TimeSpan.FromSeconds(5), TimeSpan.FromHours(2));
        await Assert.That(tinyHas).IsTrue();
        await Assert.That(tinyPercent).IsEqualTo(2.0);
    }

    [Test]
    public async Task RecentMediaItemViewModel_UpdateResumeProgress_UpdatesSubtitleAndPercent()
    {
        DispatcherQueueTestHelper.EnsureDispatcherQueue();

        var messenger = new StrongReferenceMessenger();
        var info = new MediaInfo(MediaPlaybackType.Video);
        info.VideoProperties.Duration = TimeSpan.FromMinutes(100);
        var media = new MediaViewModel(new UriMediaSource(new Uri("https://example.com/Inception.2010.1080p.mkv")), info)
        {
            Name = "Inception.2010.1080p.mkv"
        };

        var recent = new RecentMediaItemViewModel(media, messenger);
        recent.UpdateResumeProgress(TimeSpan.FromMinutes(25));

        await Assert.That(recent.DisplayTitle).IsEqualTo("Inception");
        await Assert.That(recent.EpisodeOrYearBadge).IsEqualTo("2010");
        await Assert.That(recent.HasResumeProgress).IsTrue();
        await Assert.That(recent.ResumeProgressPercent).IsEqualTo(25.0);
        await Assert.That(recent.RecentSubtitle).Contains("25:00 / 1:40:00");
    }

    [Test]
    public async Task PlayerControlsViewModel_VideoAdjustmentsAndSkipIntro85s_WorkCleanly()
    {
        DispatcherQueueTestHelper.EnsureDispatcherQueue();

        var playerContext = new PlayerContext();
        var mockPlayer = new TestMediaPlayer();
        playerContext.MediaPlayer = mockPlayer;

        var controlsVm = new PlayerControlsViewModel(
            new PlayQueueContext(),
            null!,
            null!,
            new PlayerSettingsContext(new MemorySettingsStorage()),
            null!,
            playerContext)
        {
            HasActiveItem = true,
            HasVideo = true
        };

        TimeSpan? requestedDelta = null;
        var token = new object();
        WeakReferenceMessenger.Default.Register<ChangeTimeRequestMessage>(token, (_, m) =>
        {
            requestedDelta = m.Value;
            m.Reply(new PositionChangedResult(
                TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(95),
                TimeSpan.FromSeconds(10),
                TimeSpan.FromMinutes(20)));
        });

        try
        {
            controlsVm.SkipIntroCommand.Execute(null);
            await Assert.That(requestedDelta).IsEqualTo(TimeSpan.FromSeconds(85));

            controlsVm.VideoBrightness = 1.25;
            await Assert.That(mockPlayer.LastVideoAdjustEnabled).IsTrue();
            await Assert.That(mockPlayer.LastVideoBrightness).IsEqualTo(1.25f);

            controlsVm.VideoSaturation = 1.4;
            await Assert.That(mockPlayer.LastVideoSaturation).IsEqualTo(1.4f);

            controlsVm.ResetVideoAdjustmentsCommand.Execute(null);
            await Assert.That(controlsVm.VideoBrightness).IsEqualTo(1.0);
            await Assert.That(controlsVm.VideoSaturation).IsEqualTo(1.0);
            await Assert.That(mockPlayer.LastVideoAdjustEnabled).IsFalse();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(token);
            WeakReferenceMessenger.Default.UnregisterAll(controlsVm);
        }
    }
}
