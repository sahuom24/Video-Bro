using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading.Tasks;
using Screenbox.Core.Helpers;

namespace Screenbox.Core.Tests.Helpers;

public partial class OpenSubtitlesHasherTests
{
    [Test]
    public async Task ComputeHash_WithDeterministicBuffer_MatchesOpenSubtitlesAlgorithm()
    {
        const int length = 150_000;
        byte[] data = new byte[length];

        // Put deterministic non-zero words inside first 64 KB and last 64 KB
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(0, 8), 0x0102030405060708UL);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(length - 8, 8), 0x1020304050607080UL);

        ulong expected = unchecked((ulong)length + 0x0102030405060708UL + 0x1020304050607080UL);
        string expectedHex = expected.ToString("x16");

        using var ms = new MemoryStream(data, writable: false);
        string actualHex = OpenSubtitlesHasher.ComputeHash(ms);
        (string Hash, long FileSize)? asyncResult = await OpenSubtitlesHasher.TryComputeHashAsync(ms);

        await Assert.That(actualHex).IsEqualTo(expectedHex);
        await Assert.That(asyncResult).IsNotNull();
        await Assert.That(asyncResult!.Value.Hash).IsEqualTo(expectedHex);
        await Assert.That(asyncResult.Value.FileSize).IsEqualTo(length);
    }

    [Test]
    public async Task ComputeHash_SmallStream_ThrowsAndTryReturnsNull()
    {
        byte[] tiny = new byte[1024];
        using var ms = new MemoryStream(tiny);

        await Assert.That(() => OpenSubtitlesHasher.ComputeHash(ms)).Throws<ArgumentException>();
        (string Hash, long FileSize)? asyncResult = await OpenSubtitlesHasher.TryComputeHashAsync(ms);
        await Assert.That(asyncResult).IsNull();
    }

    [Test]
    public async Task TryComputeHashAsync_NonSeekableStream_ReturnsNull()
    {
        using var nonSeekable = new NonSeekableStream();
        (string Hash, long FileSize)? result = await OpenSubtitlesHasher.TryComputeHashAsync(nonSeekable);
        await Assert.That(result).IsNull();
    }

    private sealed partial class NonSeekableStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
