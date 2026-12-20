using System.IO.Compression;
using System.Net;
using System.Text;
using MChub.Core.Mods;
using Xunit;

namespace MChub.Tests;

public sealed class ModsTests : IDisposable
{
    private readonly string _instance;
    private readonly ModManager _manager = new();

    public ModsTests()
    {
        _instance = Path.Combine(Path.GetTempPath(), "mchub-mods-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_instance, "mods"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_instance, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string MakeFabricJar(string fileName, string id, string name, string version)
    {
        var path = Path.Combine(_instance, "mods", fileName);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var entry = archive.CreateEntry("fabric.mod.json");
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write($$"""{"schemaVersion":1,"id":"{{id}}","name":"{{name}}","version":"{{version}}"}""");
        return path;
    }

    private string MakeForgeJar(string fileName, string modId, string displayName)
    {
        var path = Path.Combine(_instance, "mods", fileName);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var entry = archive.CreateEntry("META-INF/mods.toml");
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write($"modLoader=\"javafml\"\nmodId=\"{modId}\"\ndisplayName=\"{displayName}\"\nversion=\"1.2.3\"\n");
        return path;
    }

    [Fact]
    public void List_ReadsFabricMetadata()
    {
        MakeFabricJar("sodium.jar", "sodium", "Sodium", "0.6.1");

        var entry = Assert.Single(_manager.List(_instance));
        Assert.Equal("Sodium", entry.Name);
        Assert.Equal("0.6.1", entry.Version);
        Assert.Equal("fabric", entry.Loader);
        Assert.True(entry.Enabled);
    }

    [Fact]
    public void List_ReadsForgeTomlMetadata()
    {
        MakeForgeJar("appleskin.jar", "appleskin", "AppleSkin");

        var entry = Assert.Single(_manager.List(_instance));
        Assert.Equal("AppleSkin", entry.Name);
        Assert.Equal("appleskin", entry.ModId);
        Assert.Equal("forge", entry.Loader);
    }

    [Fact]
    public void SetEnabled_TogglesExtensionAndListState()
    {
        MakeFabricJar("lithium.jar", "lithium", "Lithium", "0.13");

        Assert.True(_manager.SetEnabled(_instance, "lithium.jar", enabled: false));
        Assert.True(File.Exists(Path.Combine(_instance, "mods", "lithium.jar.disabled")));

        var disabled = Assert.Single(_manager.List(_instance));
        Assert.False(disabled.Enabled);

        Assert.True(_manager.SetEnabled(_instance, "lithium.jar.disabled", enabled: true));
        Assert.True(File.Exists(Path.Combine(_instance, "mods", "lithium.jar")));
        Assert.True(Assert.Single(_manager.List(_instance)).Enabled);
    }

    [Fact]
    public void Delete_RemovesFile()
    {
        MakeFabricJar("irisshaders.jar", "iris", "Iris", "1.7");

        Assert.True(_manager.Delete(_instance, "irisshaders.jar"));
        Assert.Empty(_manager.List(_instance));
        Assert.False(_manager.Delete(_instance, "missing.jar"));
    }

    [Fact]
    public void Add_CopiesJarIntoMods()
    {
        var source = Path.Combine(_instance, "download.jar");
        File.WriteAllBytes(source, [1, 2, 3]);

        var target = _manager.Add(_instance, source);
        Assert.True(File.Exists(target));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(target));
    }
}

public sealed class ModrinthClientTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _factory;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> factory)
        {
            _factory = factory;
        }

        public Uri? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request.RequestUri;
            return Task.FromResult(_factory(request));
        }
    }

    private static HttpResponseMessage Json(string json)
        => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Search_ParsesHitsAndSendsFacets()
    {
        const string json = """
        {"hits":[
          {"project_id":"AANobbMI","slug":"sodium","title":"Sodium","description":"现代渲染优化","downloads":1000,"icon_url":"https://x/i.png","author":"jellysquid3"},
          {"project_id":"PtjYWJkn","slug":"sodium-extra","title":"Sodium Extra","description":"更多选项","downloads":500,"icon_url":null,"author":"FlashyReese"}
        ],"offset":0,"limit":2,"total_hits":2}
        """;
        var handler = new StubHandler(_ => Json(json));
        var client = new ModrinthClient(new HttpClient(handler));

        var hits = await client.SearchAsync("sodium", "1.21.1", "fabric", 2);

        Assert.Equal(2, hits.Count);
        Assert.Equal("Sodium", hits[0].Title);
        Assert.Equal("AANobbMI", hits[0].ProjectId);
        Assert.Equal(1000, hits[0].Downloads);
        Assert.Contains("project_type%3Amod", handler.LastRequest!.AbsoluteUri);
        Assert.Contains("versions%3A1.21.1", handler.LastRequest!.AbsoluteUri);
        Assert.Contains("categories%3Afabric", handler.LastRequest!.AbsoluteUri);
    }

    [Fact]
    public async Task GetVersions_ParsesFilesAndSha1()
    {
        const string json = """
        [{"id":"v1","name":"Sodium 0.6.1","version_number":"0.6.1","game_versions":["1.21.1"],"loaders":["fabric"],
          "files":[{"url":"https://cdn.modrinth.com/data/x/sodium.jar","filename":"sodium-0.6.1.jar","hashes":{"sha1":"abc123"},"size":12345}]}]
        """;
        var handler = new StubHandler(_ => Json(json));
        var client = new ModrinthClient(new HttpClient(handler));

        var versions = await client.GetVersionsAsync("AANobbMI", "1.21.1", "fabric");

        var version = Assert.Single(versions);
        Assert.Equal("0.6.1", version.VersionNumber);
        Assert.Equal(["fabric"], version.Loaders);
        var file = Assert.Single(version.Files);
        Assert.Equal("sodium-0.6.1.jar", file.Filename);
        Assert.Equal("abc123", file.Sha1);
        Assert.Contains("project/AANobbMI/version", handler.LastRequest!.AbsoluteUri);
        Assert.Contains("loaders=%5B%22fabric%22%5D", handler.LastRequest!.AbsoluteUri);
    }

    [Fact]
    public async Task Download_WritesFileAndVerifiesSha1()
    {
        var payload = Encoding.UTF8.GetBytes("jar-bytes");
        var sha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(payload)).ToLowerInvariant();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(payload),
        });
        var client = new ModrinthClient(new HttpClient(handler));
        var target = Path.Combine(Path.GetTempPath(), "mchub-mod-" + Guid.NewGuid().ToString("N") + ".jar");

        try
        {
            var file = new ModrinthFile("https://cdn.modrinth.com/x.jar", "x.jar", sha1, payload.Length);
            var size = await client.DownloadAsync(file, target);

            Assert.Equal(payload.Length, size);
            Assert.Equal(payload, File.ReadAllBytes(target));
            Assert.False(File.Exists(target + ".part"));
        }
        finally
        {
            File.Delete(target);
        }
    }

    [Fact]
    public async Task Download_RejectsBadSha1()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([1, 2, 3]),
        });
        var client = new ModrinthClient(new HttpClient(handler));
        var target = Path.Combine(Path.GetTempPath(), "mchub-mod-bad-" + Guid.NewGuid().ToString("N") + ".jar");

        var file = new ModrinthFile("https://cdn.modrinth.com/x.jar", "x.jar", "deadbeef", 3);
        await Assert.ThrowsAsync<InvalidDataException>(() => client.DownloadAsync(file, target));
        Assert.False(File.Exists(target));
        Assert.False(File.Exists(target + ".part"));
    }
}
