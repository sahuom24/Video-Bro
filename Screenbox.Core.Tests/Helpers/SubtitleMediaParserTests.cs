using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public class SubtitleMediaParserTests
{
    [Test]
    public async Task ParseFileName_StandardMovieRelease_ExtractsTitleAndYear()
    {
        ParsedMediaMetadata parsed = SubtitleMediaParser.ParseFileName("The.Matrix.1999.1080p.BluRay.x264-GROUP.mkv");

        await Assert.That(parsed.Title).IsEqualTo("The Matrix");
        await Assert.That(parsed.Year).IsEqualTo(1999);
        await Assert.That(parsed.Season).IsNull();
        await Assert.That(parsed.Episode).IsNull();
    }

    [Test]
    public async Task ParseFileName_MovieWithYearInTitle_PreservesTitleYearAndExtractsReleaseYear()
    {
        ParsedMediaMetadata parsed = SubtitleMediaParser.ParseFileName("Blade.Runner.2049.2017.2160p.WEB-DL.HEVC.mkv");

        await Assert.That(parsed.Title).IsEqualTo("Blade Runner 2049");
        await Assert.That(parsed.Year).IsEqualTo(2017);
        await Assert.That(parsed.Season).IsNull();
        await Assert.That(parsed.Episode).IsNull();
    }

    [Test]
    public async Task ParseFileName_EpisodeSxxExx_ExtractsShowTitleSeasonAndEpisode()
    {
        ParsedMediaMetadata parsed = SubtitleMediaParser.ParseFileName("Breaking.Bad.S05E14.Ozymandias.720p.WEB-DL.mkv");

        await Assert.That(parsed.Title).IsEqualTo("Breaking Bad");
        await Assert.That(parsed.Season).IsEqualTo(5);
        await Assert.That(parsed.Episode).IsEqualTo(14);
    }

    [Test]
    public async Task ParseFileName_CrossAndVerboseEpisodeFormats_ExtractSeasonAndEpisode()
    {
        ParsedMediaMetadata cross = SubtitleMediaParser.ParseFileName("The.Office.3x12.Traveling.Salesmen.avi");
        ParsedMediaMetadata verbose = SubtitleMediaParser.ParseFileName("Avatar Season 2 Episode 10 The Library.mp4");

        await Assert.That(cross.Title).IsEqualTo("The Office");
        await Assert.That(cross.Season).IsEqualTo(3);
        await Assert.That(cross.Episode).IsEqualTo(12);

        await Assert.That(verbose.Title).IsEqualTo("Avatar");
        await Assert.That(verbose.Season).IsEqualTo(2);
        await Assert.That(verbose.Episode).IsEqualTo(10);
    }

    [Test]
    public async Task ParseFileName_BracketedReleaseTags_AreStrippedCleanly()
    {
        ParsedMediaMetadata parsed = SubtitleMediaParser.ParseFileName("[YTS.MX] Inception (2010) [1080p] [WEBRip].mp4");

        await Assert.That(parsed.Title).IsEqualTo("Inception");
        await Assert.That(parsed.Year).IsEqualTo(2010);
    }
}
