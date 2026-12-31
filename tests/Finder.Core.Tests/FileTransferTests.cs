using Finder.Core.Remote;

namespace Finder.Core.Tests;

public sealed class FileTransferTests : IDisposable
{
    private static readonly RemoteAddress Address = new(RemoteProtocol.Sftp, "server", 22, "a");
    private readonly string _root = Directory.CreateTempSubdirectory("finder-transfer").FullName;
    private readonly FakeServer _server = new();
    private readonly LocalFileStore _local = new();
    private readonly IFileStore _remote;

    public FileTransferTests() => _remote = new RemoteConnections(_server.ConnectAsync, new FakePrompts()).StoreFor(Address);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Local(string name, string? text = null)
    {
        var path = Path.Combine(_root, name);
        if (text is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        return path;
    }

    private static Func<IReadOnlyList<string>, Task<ConflictChoice>> Answer(ConflictChoice choice) => _ => Task.FromResult(choice);

    private static readonly Func<IReadOnlyList<string>, Task<ConflictChoice>> NoConflicts =
        names => throw new InvalidOperationException("nečakaná zhoda: " + string.Join(", ", names));

    /// <summary>WebDAV: server prerušené nahrávanie ešte len spracúva a súbor vytvorí až po prvom pokuse o zmazanie.</summary>
    [Fact]
    public async Task Cancelled_Upload_IsRemoved_EvenWhenServerCreatesItLater()
    {
        Local("a.txt", "ahoj");
        var created = false;
        _server.OnUpload = path =>
        {
            _server.Items.Remove(path);
            _ = Task.Run(async () =>
            {
                await Task.Delay(100);
                _server.File(path, "ah");
                created = true;
            });
            throw new OperationCanceledException();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FileTransfer.CopyAsync(_local, [Local("a.txt")], _remote, "/", NoConflicts, null, default));
        Assert.True(created);
        Assert.Equal(new[] { "/" }, _server.Items.Keys);
    }

    [Fact]
    public async Task Folder_ToServerAndBack()
    {
        Local("web/index.html", "ahoj");
        Local("web/img/a.txt", "obrázok");
        var up = await FileTransfer.CopyAsync(_local, [Local("web")], _remote, "/", NoConflicts, null, default);
        Assert.Empty(up.Errors);
        Assert.Equal(new[] { "web" }, up.Created);
        Assert.Equal("obrázok", _server.Text("/web/img/a.txt"));
        Assert.DoesNotContain(_server.Items.Keys, k => k.Contains(LocalFileStore.PartSuffix));

        Directory.CreateDirectory(Local("dole"));
        var down = await FileTransfer.CopyAsync(_remote, ["/web"], _local, Local("dole"), NoConflicts, null, default);
        Assert.Empty(down.Errors);
        Assert.Equal(new[] { "/web" }, down.Completed);
        Assert.Equal("ahoj", File.ReadAllText(Local("dole/web/index.html")));
        Assert.Equal(2026, File.GetLastWriteTimeUtc(Local("dole/web/index.html")).Year);
    }

    [Theory]
    [InlineData(ConflictChoice.Replace, "nový", 1)]
    [InlineData(ConflictChoice.Skip, "starý", 0)]
    public async Task ExistingFile_AsksOnce(ConflictChoice choice, string expected, int completed)
    {
        _server.Dir("/web").File("/web/a.txt", "starý").File("/web/ostane.txt", "x");
        Local("web/a.txt", "nový");
        Local("web/b.txt", "b");
        var result = await FileTransfer.CopyAsync(_local, [Local("web")], _remote, "/", names =>
        {
            Assert.Equal("a.txt", Assert.Single(names));
            return Task.FromResult(choice);
        }, null, default);
        Assert.Equal(expected, _server.Text("/web/a.txt"));
        Assert.Equal("b", _server.Text("/web/b.txt"));
        Assert.Equal("x", _server.Text("/web/ostane.txt"));
        Assert.Equal(completed, result.Completed.Count);   // preskočené: pri presune sa zdroj nesmie zmazať
    }

    [Fact]
    public async Task CancelledConflict_ChangesNothing()
    {
        _server.File("/a.txt", "starý");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            FileTransfer.CopyAsync(_local, [Local("a.txt", "nový"), Local("b.txt", "b")], _remote, "/", Answer(ConflictChoice.Cancel), null, default));
        Assert.Equal(new[] { "/", "/a.txt" }, _server.Items.Keys.Order());
    }

    [Fact]
    public async Task InterruptedUpload_KeepsOriginal()
    {
        _server.File("/a.txt", "starý");
        _server.OnUpload = _ => throw new RemoteConnectionException("spadlo");
        await Assert.ThrowsAsync<RemoteConnectionException>(() =>
            FileTransfer.CopyAsync(_local, [Local("a.txt", "nový")], _remote, "/", Answer(ConflictChoice.Replace), null, default));
        Assert.Equal("starý", _server.Text("/a.txt"));
        Assert.Equal(2, _server.Items.Count);
    }

    [Fact]
    public async Task ReadOnlyFolder_OverwritesFileDirectly()
    {
        _server.File("/a.txt", "starý").ReadOnlyFolders.Add("/");
        var result = await FileTransfer.CopyAsync(_local, [Local("a.txt", "nový")], _remote, "/", Answer(ConflictChoice.Replace), null, default);
        Assert.Empty(result.Errors);
        Assert.Equal("nový", _server.Text("/a.txt"));
    }

    [Fact]
    public async Task HostileNames_StayInTargetFolder_AndDoNotCollide()
    {
        _server.Dir("/x").File(@"/x/..\..\zle.txt", "1").File("/x/a:b", "2").File("/x/a?b", "3");
        if (OperatingSystem.IsWindows()) _server.File("/x/README", "4").File("/x/readme", "5");
        Directory.CreateDirectory(Local("dole"));
        var result = await FileTransfer.CopyAsync(_remote, ["/x"], _local, Local("dole"), NoConflicts, null, default);
        Assert.Empty(result.Errors);
        Assert.Equal(new[] { "dole" }, Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName));
        var names = Directory.EnumerateFiles(Local("dole/x")).Select(f => Path.GetFileName(f)!).ToList();
        Assert.Contains(".._.._zle.txt", names);
        Assert.Contains("a_b", names);
        Assert.Contains("a_b (2)", names);
        Assert.Equal(OperatingSystem.IsWindows() ? 5 : 3, names.Count);
    }

    [Fact]
    public async Task Duplicate_OnServer_GetsNewName()
    {
        _server.File("/a.txt", "x");
        var result = await FileTransfer.CopyAsync(_remote, ["/a.txt"], _remote, "/", NoConflicts, null, default);
        Assert.Equal(new[] { "a (2).txt" }, result.Created);
        Assert.Equal("x", _server.Text("/a (2).txt"));
    }

    [Fact]
    public async Task MoveWithin_RenamesAndLeavesConflicts()
    {
        _server.Dir("/a").File("/a/x.txt", "x").File("/a/y.txt", "nové").Dir("/b").File("/b/y.txt", "staré").File("/b/z.txt", "z");
        var (moved, rest) = await FileTransfer.MoveWithinAsync(_remote, ["/a/x.txt", "/a/y.txt", "/b/z.txt", "/b"], "/b", default);
        Assert.Equal(new[] { "/a/x.txt" }, moved);
        Assert.Equal(new[] { "/a/y.txt", "/b" }, rest);   // zhoda názvu a priečinok sám do seba
        Assert.Equal("x", _server.Text("/b/x.txt"));
        Assert.Equal("staré", _server.Text("/b/y.txt"));
        Assert.Equal("z", _server.Text("/b/z.txt"));
    }

    [Fact]
    public async Task Rename_SwapsNames_ButNeverOverwrites()
    {
        _server.File("/a", "1").File("/b", "2").File("/c", "3");
        await FileTransfer.RenameAsync(_remote, "/", [("a", "b"), ("b", "a")], default);
        Assert.Equal(("2", "1"), (_server.Text("/a"), _server.Text("/b")));
        Assert.Equal(4, _server.Items.Count);
        await Assert.ThrowsAsync<IOException>(() => FileTransfer.RenameAsync(_remote, "/", [("a", "c")], default));
        await Assert.ThrowsAsync<IOException>(() => FileTransfer.RenameAsync(_remote, "/", [("a", "../x")], default));
        Assert.Equal("3", _server.Text("/c"));
    }

    [Fact]
    public async Task Folder_IntoItself_IsRefused()
    {
        _server.Dir("/a").Dir("/a/b");
        var result = await FileTransfer.CopyAsync(_remote, ["/a"], _remote, "/a/b", NoConflicts, null, default);
        Assert.Single(result.Errors);
        Assert.Empty(result.Completed);
    }

    [Fact]
    public async Task Delete_RemovesLinkButNotItsTarget()
    {
        _server.Dir("/data").File("/data/dolezite.txt", "x").Dir("/web").Dir("/web/odkaz").File("/web/a.txt", "a");
        _server.Links.Add("/web/odkaz");
        await FileTransfer.DeleteAsync(_remote, ["/web"], null, default);
        Assert.Equal(new[] { "/", "/data", "/data/dolezite.txt" }, _server.Items.Keys.Order());
    }

    [Fact]
    public async Task Cancel_RemovesPartialDownload()
    {
        _server.File("/a.txt", "x");
        using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _local.WriteAsync(Local("a.txt"), async s =>
        {
            await s.WriteAsync(new byte[10]);
            cancel.Cancel();
        }, null, null, cancel.Token));
        Assert.Empty(Directory.EnumerateFiles(_root));
    }
}
