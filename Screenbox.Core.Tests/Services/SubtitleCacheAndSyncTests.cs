using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Services.Subtitles;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Foundation;

namespace Screenbox.Core.Tests.Services;

public class SubtitleCacheAndSyncTests
{
    [Test]
    public async Task LocalSubtitleCacheStore_SavesAndReloadsByHashAndPathFallback()
    {
        using var fixture = new TestDirectoryFixture();
        var store = new LocalSubtitleCacheStore(fixture.DirectoryPath);

        string videoPath = @"C:\Videos\Protected\Example.Movie.2024.mkv";
        const string hash = "fedcba9876543210";
        byte[] srtBytes = Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:02,000\nCached line\n");

        string savedPath = await store.SaveAsync(hash, videoPath, "Example.Movie.2024.en.srt", srtBytes);
        await Assert.That(File.Exists(savedPath)).IsTrue();

        IReadOnlyList<string> byHash = await store.GetCachedFilePathsAsync(hash, null);
        IReadOnlyList<string> byPath = await store.GetCachedFilePathsAsync(null, videoPath);

        await Assert.That(byHash.Count).IsEqualTo(1);
        await Assert.That(byHash[0]).IsEqualTo(savedPath);
        await Assert.That(byPath.Count).IsEqualTo(1);
        await Assert.That(byPath[0]).IsEqualTo(savedPath);
    }

    [Test]
    public async Task PlaybackSessionViewModel_ChangeSubtitleDelay_OffsetsResetsAndClampsCorrectly()
    {
        DispatcherQueueTestHelper.EnsureDispatcherQueue();

        var playerContext = new PlayerContext();
        var mockPlayer = new TestMediaPlayer();
        playerContext.MediaPlayer = mockPlayer;

        var sessionVm = new PlaybackSessionViewModel(playerContext);

        try
        {
            double afterMinus = WeakReferenceMessenger.Default.Send(new ChangeSubtitleDelayRequestMessage(-500, isOffset: true));
            await Assert.That(afterMinus).IsEqualTo(-500);
            await Assert.That(sessionVm.SubtitleTimingOffset).IsEqualTo(-500);
            await Assert.That(mockPlayer.SubtitleDelay).IsEqualTo(-500);

            double afterPlus = WeakReferenceMessenger.Default.Send(new ChangeSubtitleDelayRequestMessage(500, isOffset: true));
            await Assert.That(afterPlus).IsEqualTo(0);

            double clamped = WeakReferenceMessenger.Default.Send(new ChangeSubtitleDelayRequestMessage(50000, isOffset: false));
            await Assert.That(clamped).IsEqualTo(10000);
            await Assert.That(mockPlayer.SubtitleDelay).IsEqualTo(10000);

            double reset = WeakReferenceMessenger.Default.Send(new ChangeSubtitleDelayRequestMessage(0, isOffset: false));
            await Assert.That(reset).IsEqualTo(0);
            await Assert.That(mockPlayer.SubtitleDelay).IsEqualTo(0);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(sessionVm);
        }
    }

    [Test]
    public async Task PlaybackSettingsContext_VideoBroDefaults_AreEnabledCleanly()
    {
        var storage = new MemorySettingsStorage();
        var settings = new PlaybackSettingsContext(storage);

        await Assert.That(settings.MaxVolume).IsEqualTo(200);
        await Assert.That(settings.RestorePlaybackPosition).IsTrue();
        await Assert.That(settings.PreferredOnlineSubtitleLanguage).IsEqualTo("en");
        await Assert.That(settings.SubtitleTextSize).IsEqualTo(SubtitleTextSizeOption.Normal);
        await Assert.That(settings.SubtitleStyle).IsEqualTo(SubtitleStyleOption.Default);

        settings.SubtitleTextSize = SubtitleTextSizeOption.Large;
        settings.SubtitleStyle = SubtitleStyleOption.YellowBoxed;
        settings.OpenSubtitlesApiKey = "my-key";

        var reloaded = new PlaybackSettingsContext(storage);
        await Assert.That(reloaded.SubtitleTextSize).IsEqualTo(SubtitleTextSizeOption.Large);
        await Assert.That(reloaded.SubtitleStyle).IsEqualTo(SubtitleStyleOption.YellowBoxed);
        await Assert.That(reloaded.OpenSubtitlesApiKey).IsEqualTo("my-key");
    }

    [Test]
    public async Task AspectRatioAndAppearanceHelpers_ParseAndMapDeterministically()
    {
        await Assert.That(AspectRatioHelper.TryParse("Fit", out Size fit)).IsTrue();
        await Assert.That(fit).IsEqualTo(new Size(0, 0));

        await Assert.That(AspectRatioHelper.TryParse("Fill", out Size fill)).IsTrue();
        await Assert.That(double.IsNaN(fill.Width) && double.IsNaN(fill.Height)).IsTrue();

        await Assert.That(AspectRatioHelper.TryParse("21:9", out Size ultraWide)).IsTrue();
        await Assert.That(ultraWide).IsEqualTo(new Size(21, 9));

        await Assert.That(AspectRatioHelper.TryParse("invalid", out _)).IsFalse();

        await Assert.That(SubtitleAppearanceHelper.FromTextSizeIndex(3)).IsEqualTo(SubtitleTextSizeOption.ExtraLarge);
        await Assert.That(SubtitleAppearanceHelper.ToTextSizeIndex(SubtitleTextSizeOption.Small)).IsEqualTo(0);
        await Assert.That(SubtitleAppearanceHelper.FromStyleIndex(2)).IsEqualTo(SubtitleStyleOption.Boxed);
        await Assert.That(SubtitleLanguageHelper.FindCommonLanguageIndex("en")).IsEqualTo(0);
        await Assert.That(SubtitleLanguageHelper.FindCommonLanguageIndex("hi")).IsGreaterThan(0);
        await Assert.That(SubtitleLanguageHelper.FindCommonLanguageIndex("eng")).IsEqualTo(0);
        await Assert.That(SubtitleLanguageHelper.FindCommonLanguageIndex("unknown-xx")).IsEqualTo(0);
    }
}
