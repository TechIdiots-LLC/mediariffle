using System.IO.Compression;
using System.Text;
using MediaRiffle.Server.Games;
using MediaRiffle.Server.Options;
using MediaRiffle.Server.Plugins;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaRiffle.Tests;

public class PluginStoreTests : IDisposable
{
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory();
    private PluginStore store;

    public PluginStoreTests() => store = Open();
    public void Dispose() => dir.Delete(true);

    private PluginStore Open(double minFreeGB = 0) => new(Microsoft.Extensions.Options.Options.Create(
        new MediaRiffleOptions { DataDirectory = dir.FullName, Transcoding = new() { MinFreeGB = minFreeGB } }), NullLogger<PluginStore>.Instance);

    private static string Manifest(string version = "1.0", string id = "a-game", string kind = "game", int manifest = 1) => $$"""
        { "manifest": {{manifest}}, "id": "{{id}}", "name": "A game", "version": "{{version}}", "kind": "{{kind}}",
          "files": { "at": "original", "groups": [
            { "id": "data", "name": "Data", "accept": ["*.dat", "vocals/*.wav"], "required": ["large.dat"] },
            { "id": "radio", "name": "Music", "accept": ["*/*.mp3", "*.mp3"] } ] } }
        """;

    private static MemoryStream Zip(params (string Path, string Content)[] files)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (path, content) in files)
                using (var to = zip.CreateEntry(path).Open()) to.Write(Encoding.UTF8.GetBytes(content));
        stream.Position = 0;
        return stream;
    }

    private Task<PluginManifest> Install(string manifest, string page = "page") =>
        store.InstallAsync(Zip(("plugin.json", manifest), ("index.html", page), ("src/main.js", "//")), default);

    private PluginFileGroup Group(string id) => store.Get("a-game")!.Manifest.Files!.Groups.Single(g => g.Id == id);
    private Task<string> Add(string group, string path, string content = "x") =>
        store.AddFileAsync("a-game", Group(group), path, new MemoryStream(Encoding.UTF8.GetBytes(content)), content.Length, default);

    [Fact]
    public async Task AnUpdateReplacesThePluginAndKeepsItsFiles()
    {
        await Install(Manifest());
        await Add("data", "GAME/LARGE.DAT");
        await store.InstallAsync(Zip(("plugin.json", Manifest("2.0")), ("index.html", "newer")), default);

        Assert.Equal("2.0", Assert.Single(store.All).Manifest.Version);
        Assert.Equal("newer", File.ReadAllText(store.Find(store.Get("a-game")!, "index.html")!.Value.Path));
        Assert.Null(store.Find(store.Get("a-game")!, "src/main.js"));
        Assert.Equal(["data/LARGE.DAT"], store.Index(store.Get("a-game")!));
    }

    [Fact]
    public async Task PluginsAndWhetherTheyreOnAreThereAfterARestart()
    {
        await Install(Manifest());
        Assert.True(store.HasGames);
        await store.SetEnabledAsync("a-game", false);
        Assert.False(store.HasGames);
        store = Open();
        Assert.False(Assert.Single(store.All).Enabled);
        // An update leaves it off
        await Install(Manifest("2.0"));
        Assert.False(store.Get("a-game")!.Enabled);
        await store.SetEnabledAsync("a-game", true);
        Assert.True(Open().HasGames);
    }

    [Fact]
    public async Task AnUpdateStoppedHalfwayLeavesTheVersionFromBefore()
    {
        await Install(Manifest());
        var app = Path.Combine(dir.FullName, "plugins", "a-game", "app");
        Directory.Move(app, app + ".old");
        store = Open();
        Assert.Equal("1.0", store.Get("a-game")!.Manifest.Version);
    }

    [Fact]
    public async Task FilesAreKeptByThePartOfTheirPathThePatternNames()
    {
        await Install(Manifest());
        Assert.Equal(["large.dat"], PluginStore.Missing(Group("data"), store.Files("a-game", Group("data"))));
        Assert.Equal("LARGE.DAT", await Add("data", "WIN95/SC2K/DATA/LARGE.DAT", "one"));
        // The same name in another case is the same file
        Assert.Equal("LARGE.DAT", await Add("data", "large.dat", "three"));
        Assert.Equal("vocals/hi.wav", await Add("data", @"GTA2\data\vocals\hi.wav"));
        Assert.Equal("Jazz/one.mp3", await Add("radio", "Music/Jazz/one.mp3"));
        Assert.Equal("loose.mp3", await Add("radio", "loose.mp3"));

        Assert.Empty(PluginStore.Missing(Group("data"), store.Files("a-game", Group("data"))));
        var plugin = store.Get("a-game")!;
        Assert.Equal(["data/LARGE.DAT", "data/vocals/hi.wav", "radio/Jazz/one.mp3", "radio/loose.mp3"], store.Index(plugin));
        var found = store.Find(plugin, "original/data/LARGE.DAT")!.Value;
        Assert.True(found.Added);
        Assert.Equal("three", File.ReadAllText(found.Path));

        store.RemoveFiles("a-game", Group("radio"));
        Assert.Equal(["data/LARGE.DAT", "data/vocals/hi.wav"], store.Index(plugin));
    }

    [Theory]
    [InlineData("data", "readme.txt")]
    [InlineData("data", "hi.wav")]                  // only from vocals/
    [InlineData("data", "")]
    [InlineData("radio", "../one.mp3")]
    [InlineData("radio", "a/..mp3")]
    [InlineData("radio", ".hidden/one.mp3")]
    public async Task OtherFilesArentTaken(string group, string path)
    {
        await Install(Manifest());
        await Assert.ThrowsAsync<PackageException>(() => Add(group, path));
        Assert.Empty(store.Index(store.Get("a-game")!));
    }

    [Theory]
    [InlineData("../../mediariffle.db")]
    [InlineData("original/../../app/plugin.json")]
    [InlineData("/etc/passwd")]
    [InlineData("src//main.js")]
    [InlineData(@"..\..\mediariffle.db")]
    [InlineData("C:/Windows/win.ini")]
    public async Task NothingOutsideThePluginIsServed(string path)
    {
        await Install(Manifest());
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "mediariffle.db"), "secret");
        Assert.Null(store.Find(store.Get("a-game")!, path));
    }

    [Theory]
    [InlineData("../outside.js")]
    [InlineData("/outside.js")]
    [InlineData("a/../../outside.js")]
    [InlineData(@"a\outside.js")]
    public async Task AZipWithAFileOutsideItsFolderIsRefused(string path)
    {
        await Assert.ThrowsAsync<PackageException>(() =>
            store.InstallAsync(Zip(("plugin.json", Manifest()), ("index.html", ""), (path, "x")), default));
        Assert.Empty(store.All);
    }

    [Fact]
    public async Task WhatIsntAPluginIsRefused_AndTheOneInPlaceStays()
    {
        await Install(Manifest());
        await Assert.ThrowsAsync<PackageException>(() => store.InstallAsync(new MemoryStream([1, 2, 3]), default));
        await Assert.ThrowsAsync<PackageException>(() => store.InstallAsync(Zip(("index.html", "")), default));
        await Assert.ThrowsAsync<PackageException>(() => store.InstallAsync(Zip(("plugin.json", "{"), ("index.html", "")), default));
        await Assert.ThrowsAsync<PackageException>(() => store.InstallAsync(Zip(("plugin.json", Manifest("2.0"))), default));   // no page
        await Assert.ThrowsAsync<PackageException>(() => Install(Manifest(id: "../x")));
        await Assert.ThrowsAsync<PackageException>(() => Install(Manifest(kind: "theme")));
        await Assert.ThrowsAsync<PackageException>(() => Install(Manifest(manifest: 2)));
        Assert.Equal("1.0", Assert.Single(store.All).Manifest.Version);
        Assert.NotNull(store.Find(store.Get("a-game")!, "index.html"));
    }

    [Fact]
    public async Task NothingIsWrittenWhenTheDiskIsNearlyFull()
    {
        await Install(Manifest());
        store = Open(minFreeGB: 1e9);
        await Assert.ThrowsAsync<PackageException>(() => Add("data", "large.dat"));
        await Assert.ThrowsAsync<PackageException>(() => Install(Manifest("2.0")));
        Assert.Empty(store.Index(store.Get("a-game")!));
    }

    [Fact]
    public async Task RemovingAPluginTakesItsFiles()
    {
        await Install(Manifest());
        await Add("data", "large.dat");
        Assert.True(await store.RemoveAsync("a-game"));
        Assert.False(Directory.Exists(Path.Combine(dir.FullName, "plugins", "a-game")));
        Assert.False(await store.RemoveAsync("a-game"));
    }
}
