using System.IO;
using System.IO.Compression;
using System.Text;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models.Subtitles;

namespace Screenbox.Core.Tests.Helpers;

public class SubtitleArchiveExtractorTests
{
    [Test]
    public async Task Extract_RawSrtAndVtt_ReturnsCleanPayload()
    {
        byte[] srtBytes = Encoding.UTF8.GetBytes("1\r\n00:00:01,000 --> 00:00:02,500\r\nHello world!\r\n");
        DownloadedSubtitlePayload? srt = SubtitleArchiveExtractor.Extract(srtBytes, "movie.en.srt");

        await Assert.That(srt).IsNotNull();
        await Assert.That(srt!.Extension).IsEqualTo(".srt");
        await Assert.That(srt.FileName).IsEqualTo("movie.en.srt");
        await Assert.That(Encoding.UTF8.GetString(srt.Content)).Contains("Hello world!");

        byte[] vttBytes = Encoding.UTF8.GetBytes("WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nHi!\n");
        DownloadedSubtitlePayload? vtt = SubtitleArchiveExtractor.Extract(vttBytes, "caption.txt");
        await Assert.That(vtt).IsNotNull();
        await Assert.That(vtt!.Extension).IsEqualTo(".vtt");
    }

    [Test]
    public async Task Extract_GzipStream_DecompressesSubtitleBytes()
    {
        byte[] original = Encoding.UTF8.GetBytes("1\n00:00:02,000 --> 00:00:04,000\nFrom gzip\n");
        byte[] compressed;
        using (var ms = new MemoryStream())
        {
            using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            {
                gz.Write(original, 0, original.Length);
            }

            compressed = ms.ToArray();
        }

        DownloadedSubtitlePayload? payload = SubtitleArchiveExtractor.Extract(compressed, "sub.srt.gz");
        await Assert.That(payload).IsNotNull();
        await Assert.That(payload!.Extension).IsEqualTo(".srt");
        await Assert.That(Encoding.UTF8.GetString(payload.Content)).Contains("From gzip");
    }

    [Test]
    public async Task Extract_ZipArchive_SelectsMatchingSubtitleEntryAndIgnoresMetadata()
    {
        byte[] zipBytes;
        using (var ms = new MemoryStream())
        {
            using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                WriteZipEntry(archive, "__MACOSX/._movie.srt", "junk");
                WriteZipEntry(archive, "readme.nfo", "info");
                WriteZipEntry(archive, "Dune.2021.BluRay.srt", "1\n00:00:05,000 --> 00:00:07,000\nDesert power\n");
                WriteZipEntry(archive, "Other.Release.srt", "1\n00:00:05,000 --> 00:00:07,000\nShort\n");
            }

            zipBytes = ms.ToArray();
        }

        DownloadedSubtitlePayload? extracted = SubtitleArchiveExtractor.Extract(zipBytes, "bundle.zip", "Dune.2021.BluRay");
        await Assert.That(extracted).IsNotNull();
        await Assert.That(extracted!.FileName).IsEqualTo("Dune.2021.BluRay.srt");
        await Assert.That(Encoding.UTF8.GetString(extracted.Content)).Contains("Desert power");
    }

    [Test]
    public async Task Extract_HtmlErrorPage_ReturnsNull()
    {
        byte[] html = Encoding.UTF8.GetBytes("<!DOCTYPE html><html><body>Just a moment...</body></html>");
        DownloadedSubtitlePayload? result = SubtitleArchiveExtractor.Extract(html, "sub.srt");
        await Assert.That(result).IsNull();
    }

    private static void WriteZipEntry(ZipArchive archive, string entryName, string text)
    {
        ZipArchiveEntry entry = archive.CreateEntry(entryName);
        using Stream stream = entry.Open();
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
    }
}
