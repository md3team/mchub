using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MChub.Core.Download;
using MChub.Core.Models;

namespace MChub.Tests;

public sealed class DownloadEngineTests
{
    private static byte[] CreatePayload(int size) =>
        Enumerable.Range(0, size).Select(i => (byte)(i % 251)).ToArray();

    private static string Sha1(byte[] data) =>
        Convert.ToHexString(SHA1.HashData(data)).ToLowerInvariant();

    [Fact]
    public async Task DownloadsWholeFileWithChunksAndVerifiesSha1()
    {
        var dir = TempDir.Create();
        try
        {
            var payload = CreatePayload(200 * 1024);
            var handler = new RangeHttpHandler(payload);
            using var engine = new DownloadEngine(4, 64, new HttpClient(handler));
            var dest = Path.Combine(dir, "sub", "file.bin");

            var result = await engine.RunAsync(
            [
                new DownloadTaskItem
                {
                    Url = "https://example.com/file.bin",
                    DestinationPath = dest,
                    Sha1 = Sha1(payload),
                    Size = payload.Length,
                },
            ]);

            Assert.True(result.Success);
            Assert.Equal(1, result.DownloadedFiles);
            Assert.Equal(payload, await File.ReadAllBytesAsync(dest));
            Assert.Equal(4, handler.RequestedRanges.Count);
            Assert.False(File.Exists(dest + ".part"));
            Assert.False(File.Exists(dest + ".mchub.json"));
        }
        finally
        {
            TempDir.Cleanup(dir);
        }
    }

    [Fact]
    public async Task ResumesFromExistingPartAndState()
    {
        var dir = TempDir.Create();
        try
        {
            var payload = CreatePayload(256 * 1024);
            var handler = new RangeHttpHandler(payload);
            using var engine = new DownloadEngine(4, 64, new HttpClient(handler));
            var dest = Path.Combine(dir, "resume.bin");
            var part = dest + ".part";

            await File.WriteAllBytesAsync(part, payload[..(128 * 1024)]);
            var state = new
            {
                TotalSize = payload.Length,
                ChunkSize = 65536,
                Done = new[] { true, true, false, false },
            };
            await File.WriteAllTextAsync(dest + ".mchub.json", JsonSerializer.Serialize(state));

            var result = await engine.RunAsync(
            [
                new DownloadTaskItem
                {
                    Url = "https://example.com/resume.bin",
                    DestinationPath = dest,
                    Sha1 = Sha1(payload),
                    Size = payload.Length,
                },
            ]);

            Assert.True(result.Success);
            Assert.Equal(2, handler.RequestedRanges.Count);
            Assert.Equal(payload, await File.ReadAllBytesAsync(dest));
        }
        finally
        {
            TempDir.Cleanup(dir);
        }
    }

    [Fact]
    public async Task FallsBackToMirrorWhenPrimaryFails()
    {
        var dir = TempDir.Create();
        try
        {
            var payload = CreatePayload(64 * 1024);
            var handler = new RangeHttpHandler(payload)
            {
                Override = request => request.RequestUri!.Host == "bad.example"
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : null,
            };
            using var engine = new DownloadEngine(4, 64, new HttpClient(handler));
            var dest = Path.Combine(dir, "mirror.bin");

            var result = await engine.RunAsync(
            [
                new DownloadTaskItem
                {
                    Url = "https://bad.example/file.bin",
                    Mirrors = ["https://good.example/file.bin"],
                    DestinationPath = dest,
                    Sha1 = Sha1(payload),
                    Size = payload.Length,
                },
            ]);

            Assert.True(result.Success);
            Assert.Equal(payload, await File.ReadAllBytesAsync(dest));
        }
        finally
        {
            TempDir.Cleanup(dir);
        }
    }

    [Fact]
    public async Task SkipsFileThatAlreadyExistsWithMatchingHash()
    {
        var dir = TempDir.Create();
        try
        {
            var payload = CreatePayload(32 * 1024);
            var handler = new RangeHttpHandler(payload);
            using var engine = new DownloadEngine(4, 64, new HttpClient(handler));
            var dest = Path.Combine(dir, "exists.bin");
            await File.WriteAllBytesAsync(dest, payload);

            var result = await engine.RunAsync(
            [
                new DownloadTaskItem
                {
                    Url = "https://example.com/exists.bin",
                    DestinationPath = dest,
                    Sha1 = Sha1(payload),
                    Size = payload.Length,
                },
            ]);

            Assert.True(result.Success);
            Assert.Equal(1, result.SkippedFiles);
            Assert.Empty(handler.RequestedRanges);
        }
        finally
        {
            TempDir.Cleanup(dir);
        }
    }
}
