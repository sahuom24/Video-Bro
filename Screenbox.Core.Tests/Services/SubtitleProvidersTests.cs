using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models.Subtitles;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.Services.Subtitles;
using Screenbox.Core.Tests.Helpers;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Search;

namespace Screenbox.Core.Tests.Services;

public partial class SubtitleProvidersTests
{
    [Test]
    public async Task StremioOpenSubtitlesProvider_SearchAndDownload_ParsesHashMatchAndSeries()
    {
        List<Uri> requestedUris = [];
        using var handler = new MockHttpMessageHandler(req =>
        {
            requestedUris.Add(req.RequestUri!);
            string url = req.RequestUri!.ToString();

            if (url.Contains("opensubtitles-v3.strem.io/subtitles/series/tt0903747:5:14/videoHash=0123456789abcdef&videoSize=104857600.json"))
            {
                return MockHttpMessageHandler.JsonResponse("""
                    {
                      "subtitles": [
                        {
                          "id": "sub1",
                          "url": "https://subs.example.test/bb-s05e14.srt",
                          "lang": "eng",
                          "m": "h",
                          "subtitleFileName": "Breaking.Bad.S05E14.srt",
                          "movieReleaseName": "Breaking.Bad.S05E14.720p.WEB-DL",
                          "hearingImpaired": false
                        },
                        {
                          "id": "sub2",
                          "url": "https://subs.example.test/bb-es.srt",
                          "lang": "spa",
                          "m": "n",
                          "subtitleFileName": "Breaking.Bad.S05E14.es.srt"
                        }
                      ]
                    }
                    """);
            }

            if (url == "https://subs.example.test/bb-s05e14.srt")
            {
                return MockHttpMessageHandler.BytesResponse(
                    Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:02,000\nSay my name\n"));
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var httpClient = new HttpClient(handler);
        var provider = new StremioOpenSubtitlesProvider(httpClient, new FixedImdbLookupService("tt0903747"));

        var query = new SubtitleSearchQuery
        {
            Title = "Breaking Bad",
            Season = 5,
            Episode = 14,
            OpenSubtitlesHash = "0123456789abcdef",
            FileSizeBytes = 104857600,
            Languages = (string[])["en"]
        };

        IReadOnlyList<OnlineSubtitleResult> results = await provider.SearchAsync(query);

        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].IsHashMatch).IsTrue();
        await Assert.That(results[0].LanguageCode).IsEqualTo("en");
        await Assert.That(results[0].FileName).IsEqualTo("Breaking.Bad.S05E14.srt");

        DownloadedSubtitlePayload? downloaded = await provider.DownloadAsync(results[0]);
        await Assert.That(downloaded).IsNotNull();
        await Assert.That(Encoding.UTF8.GetString(downloaded!.Content)).Contains("Say my name");
        await Assert.That(requestedUris.Count).IsEqualTo(2);
    }

    [Test]
    public async Task OpenSubtitlesLegacyRestProvider_SearchAndGzipDownload_ExtractsSubtitles()
    {
        List<string> paths = [];
        byte[] gzSrt = CreateGzip("1\n00:00:05,000 --> 00:00:07,000\nThere is no spoon\n");

        using var handler = new MockHttpMessageHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            paths.Add(url);

            if (url.Contains("/moviehash-abcdef0123456789"))
            {
                return MockHttpMessageHandler.JsonResponse("""
                    [
                      {
                        "MatchedBy": "moviehash",
                        "IDSubtitleFile": "98765",
                        "SubFileName": "The.Matrix.1999.srt",
                        "MovieReleaseName": "The.Matrix.1999.1080p.BluRay",
                        "SubLanguageID": "eng",
                        "ISO639": "en",
                        "SubHearingImpaired": "1",
                        "SubFormat": "srt",
                        "SubDownloadsCnt": "1234",
                        "SubRating": "9.5",
                        "SubDownloadLink": "https://dl.legacy.test/98765.gz"
                      }
                    ]
                    """);
            }

            if (url.Contains("/query-The%20Matrix%201999"))
            {
                return MockHttpMessageHandler.JsonResponse("[]");
            }

            if (url == "https://dl.legacy.test/98765.gz")
            {
                return MockHttpMessageHandler.BytesResponse(gzSrt);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var httpClient = new HttpClient(handler);
        var provider = new OpenSubtitlesLegacyRestProvider(httpClient);

        var query = new SubtitleSearchQuery
        {
            Title = "The Matrix",
            Year = 1999,
            OpenSubtitlesHash = "abcdef0123456789",
            FileSizeBytes = 2000000,
            Languages = (string[])["en"]
        };

        IReadOnlyList<OnlineSubtitleResult> results = await provider.SearchAsync(query);
        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].IsHashMatch).IsTrue();
        await Assert.That(results[0].IsHearingImpaired).IsTrue();
        await Assert.That(results[0].DownloadCount).IsEqualTo(1234);

        DownloadedSubtitlePayload? payload = await provider.DownloadAsync(results[0]);
        await Assert.That(payload).IsNotNull();
        await Assert.That(Encoding.UTF8.GetString(payload!.Content)).Contains("There is no spoon");
    }

    [Test]
    public async Task OpenSubtitlesApiProvider_RequiresApiKey_AndHandlesSearchAndDownload()
    {
        var storage = new MemorySettingsStorage();
        var settings = new PlaybackSettingsContext(storage);

        using var handler = new MockHttpMessageHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            if (url.StartsWith("https://api.opensubtitles.com/api/v1/subtitles", StringComparison.Ordinal))
            {
                return MockHttpMessageHandler.JsonResponse("""
                    {
                      "data": [
                        {
                          "id": "444",
                          "attributes": {
                            "language": "en",
                            "download_count": 500,
                            "ratings": 8.2,
                            "hearing_impaired": false,
                            "moviehash_match": true,
                            "release": "Inception.2010.1080p.BluRay",
                            "files": [ { "file_id": 777111, "file_name": "Inception.2010.en.srt" } ]
                          }
                        }
                      ]
                    }
                    """);
            }

            if (url == "https://api.opensubtitles.com/api/v1/download")
            {
                return MockHttpMessageHandler.JsonResponse("""
                    {
                      "link": "https://cdn.opensubtitles.test/file777111.srt",
                      "file_name": "Inception.2010.en.srt"
                    }
                    """);
            }

            if (url == "https://cdn.opensubtitles.test/file777111.srt")
            {
                return MockHttpMessageHandler.BytesResponse(Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:03,000\nDream within a dream\n"));
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var httpClient = new HttpClient(handler);
        var provider = new OpenSubtitlesApiProvider(httpClient, settings);

        await Assert.That(provider.IsConfigured).IsFalse();
        settings.OpenSubtitlesApiKey = "test-api-key";
        await Assert.That(provider.IsConfigured).IsTrue();

        IReadOnlyList<OnlineSubtitleResult> results = await provider.SearchAsync(new SubtitleSearchQuery
        {
            Title = "Inception",
            Year = 2010,
            Languages = (string[])["en"]
        });

        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].IsHashMatch).IsTrue();
        await Assert.That(results[0].DownloadKeyOrUrl).IsEqualTo("777111");

        DownloadedSubtitlePayload? downloaded = await provider.DownloadAsync(results[0]);
        await Assert.That(downloaded).IsNotNull();
        await Assert.That(Encoding.UTF8.GetString(downloaded!.Content)).Contains("Dream within a dream");
    }

    [Test]
    public async Task SubDlSubtitleProvider_SearchAndZipDownload_WorksWhenConfigured()
    {
        var settings = new PlaybackSettingsContext(new MemorySettingsStorage())
        {
            SubDlApiKey = "subdl-key"
        };

        byte[] zipBytes = CreateZip("Dune.Part.Two.2024.srt", "1\n00:00:02,000 --> 00:00:04,000\nLisan al Gaib\n");
        using var handler = new MockHttpMessageHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            if (url.Contains("api.subdl.com/api/v1/subtitles"))
            {
                return MockHttpMessageHandler.JsonResponse("""
                    {
                      "status": true,
                      "subtitles": [
                        {
                          "release_name": "Dune.Part.Two.2024.WEB-DL",
                          "name": "Dune.Part.Two.2024.srt",
                          "lang": "english",
                          "url": "/subtitle/12345-67890.zip",
                          "hi": false
                        }
                      ]
                    }
                    """);
            }

            if (url == "https://dl.subdl.com/subtitle/12345-67890.zip")
            {
                return MockHttpMessageHandler.BytesResponse(zipBytes);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var httpClient = new HttpClient(handler);
        var provider = new SubDlSubtitleProvider(httpClient, settings);

        IReadOnlyList<OnlineSubtitleResult> results = await provider.SearchAsync(new SubtitleSearchQuery
        {
            Title = "Dune Part Two",
            Year = 2024,
            Languages = (string[])["en"]
        });

        await Assert.That(results.Count).IsEqualTo(1);
        DownloadedSubtitlePayload? downloaded = await provider.DownloadAsync(results[0]);
        await Assert.That(downloaded).IsNotNull();
        await Assert.That(Encoding.UTF8.GetString(downloaded!.Content)).Contains("Lisan al Gaib");
    }

    [Test]
    public async Task OnlineSubtitleService_RanksHashMatchFirstAndSurvivesFailingProvider()
    {
        var failingProvider = new StubProvider("failing", "Broken Provider", throwOnSearch: true);
        var workingProvider = new StubProvider(
            "opensubtitles-public",
            "Working Provider",
            results: (OnlineSubtitleResult[])
            [
                new OnlineSubtitleResult
                {
                    ProviderId = "opensubtitles-public",
                    ProviderDisplayName = "Working Provider",
                    SubtitleId = "1",
                    FileName = "Movie.CAM.srt",
                    ReleaseName = "Movie.CAM",
                    IsHashMatch = false,
                    DownloadCount = 9999
                },
                new OnlineSubtitleResult
                {
                    ProviderId = "opensubtitles-public",
                    ProviderDisplayName = "Working Provider",
                    SubtitleId = "2",
                    FileName = "Movie.BluRay.srt",
                    ReleaseName = "Movie.1080p.BluRay",
                    IsHashMatch = true,
                    DownloadCount = 50
                }
            ]);

        var service = new OnlineSubtitleService(
            (ISubtitleProvider[])[failingProvider, workingProvider],
            new MinimalFilesService(),
            new StubSubtitleCacheService(),
            new PlaybackSettingsContext(new MemorySettingsStorage()),
            NullLogger<OnlineSubtitleService>.Instance);

        SubtitleSearchOutcome outcome = await service.SearchAsync(new SubtitleSearchQuery
        {
            Title = "Movie",
            OriginalFileName = "Movie.1080p.BluRay.mkv"
        });

        await Assert.That(outcome.Results.Count).IsEqualTo(2);
        await Assert.That(outcome.Results[0].SubtitleId).IsEqualTo("2");
        await Assert.That(outcome.ProviderErrors.Count).IsEqualTo(1);
        await Assert.That(outcome.ProviderErrors[0]).Contains("Broken Provider");
    }

    [Test]
    public async Task ImdbTitleLookupService_SelectBestImdbId_PrefersMatchingYearAndKind()
    {
        using var handler = new MockHttpMessageHandler(_ =>
            MockHttpMessageHandler.JsonResponse("""
                {
                  "d": [
                    { "id": "tt0000001", "l": "The Office", "qid": "movie", "y": 2001 },
                    { "id": "tt0386676", "l": "The Office", "qid": "tvSeries", "y": 2005 }
                  ]
                }
                """));
        using var httpClient = new HttpClient(handler);
        var service = new ImdbTitleLookupService(httpClient);

        string? seriesId = await service.FindImdbIdAsync("The Office", null, isSeries: true);
        await Assert.That(seriesId).IsEqualTo("tt0386676");
    }

    private static byte[] CreateGzip(string content)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            gz.Write(bytes, 0, bytes.Length);
        }

        return ms.ToArray();
    }

    private static byte[] CreateZip(string entryName, string content)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.CreateEntry(entryName);
            using Stream s = entry.Open();
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            s.Write(bytes, 0, bytes.Length);
        }

        return ms.ToArray();
    }

    private sealed class FixedImdbLookupService(string imdbId) : IImdbTitleLookupService
    {
        public Task<string?> FindImdbIdAsync(string title, int? year, bool isSeries, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(imdbId);
    }

    private sealed class StubProvider(
        string id,
        string displayName,
        bool throwOnSearch = false,
        IReadOnlyList<OnlineSubtitleResult>? results = null) : ISubtitleProvider
    {
        public string Id => id;
        public string DisplayName => displayName;
        public bool RequiresApiKey => false;
        public bool IsConfigured => true;

        public Task<IReadOnlyList<OnlineSubtitleResult>> SearchAsync(SubtitleSearchQuery query, CancellationToken cancellationToken = default)
        {
            if (throwOnSearch)
            {
                throw new HttpRequestException("Simulated network timeout");
            }

            return Task.FromResult(results ?? []);
        }

        public Task<DownloadedSubtitlePayload?> DownloadAsync(OnlineSubtitleResult result, CancellationToken cancellationToken = default) =>
            Task.FromResult<DownloadedSubtitlePayload?>(null);
    }

    private sealed class StubSubtitleCacheService : ISubtitleCacheService
    {
        public Task<SubtitleDownloadOutcome> SaveDownloadedSubtitleAsync(DownloadedSubtitlePayload payload, IStorageFile? sourceVideoFile, string? mediaLocation, string? mediaHash, string languageCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StorageFile>> GetCachedSubtitlesAsync(IStorageFile? sourceVideoFile, string? mediaLocation, string? mediaHash, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StorageFile>>([]);
    }

    private sealed class MinimalFilesService : IFilesService
    {
        public Task<StorageFileQueryResult?> GetNeighboringFilesQueryAsync(StorageFile file, QueryOptions? options = null) => Task.FromResult<StorageFileQueryResult?>(null);
        public Task<StorageFile?> GetNextFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFile?> GetPreviousFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => Task.FromResult<StorageFile?>(null);
        public StorageItemQueryResult GetSupportedItems(StorageFolder folder) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<uint> GetSupportedItemCountAsync(StorageFolder folder) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickFileAsync(params string[] formats) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<IReadOnlyList<StorageFile>> PickMultipleFilesAsync(params string[] formats) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickSaveFileAsync(string suggestedFileName, IDictionary<string, IList<string>> fileTypes, PickerLocationId startLocation = PickerLocationId.ComputerFolder) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<StorageFolder> PickFolderAsync() => throw new NotSupportedException();
        public Task OpenFileLocationAsync(string path) => Task.CompletedTask;
        public Task OpenFileLocationAsync(StorageFile file) => Task.CompletedTask;
        public Task OpenFolderAsync(StorageFolder folder) => Task.CompletedTask;
        public string? AddToRecent(IStorageItem item) => null;
        public Windows.Foundation.IAsyncOperation<StorageFolder> GetFrameCaptureFolderAsync(string token) => throw new NotSupportedException();
        public string SetFrameCaptureFolder(StorageFolder folder, string? previousToken = null) => throw new NotSupportedException();
        public Task<StorageFile> SaveSnapshotAsync(IMediaPlayer mediaPlayer, string frameCaptureFolderToken) => throw new NotSupportedException();
        public Task<StorageFile?> TryGetFileFromPathAsync(string path) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromPathAsync(string path) => Task.FromResult<StorageFolder?>(null);
        public Task<StorageFile?> TryGetFileFromTokenAsync(string? token) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromTokenAsync(string? token) => Task.FromResult<StorageFolder?>(null);
        public Task<StorageFile?> ResolveFileAsync(IFileMediaSource fileSource) => Task.FromResult<StorageFile?>(null);
    }

    private sealed partial class MockHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));

        public static HttpResponseMessage JsonResponse(string json) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

        public static HttpResponseMessage BytesResponse(byte[] bytes) =>
            new(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes)
            };
    }
}
