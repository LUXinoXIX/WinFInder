using System.Security.Cryptography;
using Finder.Core.Remote;
using Finder.Remote;

namespace Finder.Core.Tests;

/// <summary>
/// Skutočné pripojenie na skúšobné servery (tools/remote-test-server.py). Bežia len s premennou FINDER_TEST_REMOTE = prvý port;
/// v CI ju nastaví workflow.
/// </summary>
public sealed class RemoteServerTests : IDisposable
{
    private static readonly int Port = int.TryParse(Environment.GetEnvironmentVariable("FINDER_TEST_REMOTE"), out var port) ? port : 0;

    private readonly string _root = Directory.CreateTempSubdirectory("finder-remote").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private sealed class ServerFactAttribute : FactAttribute
    {
        public ServerFactAttribute(string? variable = null)
        {
            if (Port == 0 || variable is not null && Environment.GetEnvironmentVariable(variable) is null)
                Skip = "Skúšobný server nebeží (tools/remote-test-server.py, FINDER_TEST_REMOTE).";
        }
    }

    [ServerFact] public Task Sftp() => WholeRound(RemoteProtocol.Sftp);
    [ServerFact] public Task Ftp() => WholeRound(RemoteProtocol.Ftp);
    [ServerFact] public Task Ftps() => WholeRound(RemoteProtocol.Ftps);
    [ServerFact] public Task WebDav() => WholeRound(RemoteProtocol.Dav);
    [ServerFact] public Task WebDavs() => WholeRound(RemoteProtocol.Davs);

    /// <summary>Kľúč SSH chránený heslom „tajne" (FINDER_TEST_KEY = súbor; server ho dostane cez FINDER_TEST_PUBLIC_KEY).</summary>
    [ServerFact("FINDER_TEST_KEY")]
    public async Task Sftp_WithKey()
    {
        var file = Environment.GetEnvironmentVariable("FINDER_TEST_KEY")!;
        var address = Address(RemoteProtocol.Sftp);
        var fingerprint = (await Assert.ThrowsAsync<RemoteIdentityException>(() =>
            RemoteClients.ConnectAsync(address, new RemoteCredentials("tajne", file), null, default))).Fingerprint;
        await Assert.ThrowsAsync<RemoteAuthenticationException>(() => RemoteClients.ConnectAsync(address, new RemoteCredentials("", file), fingerprint, default));
        await Assert.ThrowsAsync<RemoteAuthenticationException>(() => RemoteClients.ConnectAsync(address, new RemoteCredentials("zle", file), fingerprint, default));
        await using var client = await RemoteClients.ConnectAsync(address, new RemoteCredentials("tajne", file), fingerprint, default);
        Assert.Equal("/", client.HomeDirectory);
    }

    [ServerFact]
    public async Task ClosedPort_ReportsUnreachable() => await Assert.ThrowsAsync<RemoteConnectionException>(() =>
        RemoteClients.ConnectAsync(new RemoteAddress(RemoteProtocol.Sftp, "127.0.0.1", 1, "a"), new RemoteCredentials(""), null, default));

    private static RemoteAddress Address(RemoteProtocol protocol) =>
        new(protocol, "127.0.0.1", Port + protocol switch { RemoteProtocol.Sftp => 0, RemoteProtocol.Ftp => 1, RemoteProtocol.Ftps => 2, RemoteProtocol.Dav => 3, _ => 4 }, "skuska");

    private static FakePrompts Prompts(params string[] passwords)
    {
        var prompts = new FakePrompts { Trusted = null };
        prompts.Passwords.Clear();
        foreach (var p in passwords) prompts.Passwords.Enqueue(p);
        return prompts;
    }

    private async Task WholeRound(RemoteProtocol protocol)
    {
        var prompts = Prompts("zle", "skuska");
        var connections = new RemoteConnections(RemoteClients.ConnectAsync, prompts);
        var address = Address(protocol);
        var remote = connections.StoreFor(address);
        Assert.StartsWith("/", await connections.HomeDirectoryAsync(address, default));
        Assert.Equal(2, prompts.Errors.Count);
        Assert.NotNull(prompts.Errors[1]);
        Assert.Equal(address.IsUnencrypted ? 0 : 1, prompts.Confirmations.Count);

        var local = new LocalFileStore();
        var data = RandomNumberGenerator.GetBytes(3_000_000);
        var folder = Path.Combine(_root, "Priečinok č. 1");
        Directory.CreateDirectory(Path.Combine(folder, "vnútri"));
        await File.WriteAllBytesAsync(Path.Combine(folder, "vnútri", "veľký súbor.bin"), data);
        await File.WriteAllTextAsync(Path.Combine(folder, "prázdny.txt"), "");
        File.SetLastWriteTimeUtc(Path.Combine(folder, "vnútri", "veľký súbor.bin"), new DateTime(2025, 5, 6, 7, 8, 9, DateTimeKind.Utc));

        var target = "/test-" + protocol + "-" + Guid.NewGuid().ToString("N")[..6];
        await remote.CreateDirectoryAsync(target, default);
        long reported = 0;
        var up = await FileTransfer.CopyAsync(local, [folder], remote, target, _ => throw new InvalidOperationException(),
            new Watch(p => reported = Math.Max(reported, p.Bytes)), default);
        Assert.Empty(up.Errors);
        Assert.Equal(data.Length, reported);

        // Znova: nahradiť existujúce.
        data[0] ^= 1;
        await File.WriteAllBytesAsync(Path.Combine(folder, "vnútri", "veľký súbor.bin"), data);
        File.SetLastWriteTimeUtc(Path.Combine(folder, "vnútri", "veľký súbor.bin"), new DateTime(2025, 5, 6, 7, 8, 9, DateTimeKind.Utc));
        var again = await FileTransfer.CopyAsync(local, [folder], remote, target, _ => Task.FromResult(ConflictChoice.Replace), null, default);
        Assert.Empty(again.Errors);

        var inside = target + "/Priečinok č. 1/vnútri";
        var entry = Assert.Single(await remote.ListAsync(inside, default));
        Assert.Equal(("veľký súbor.bin", (long)data.Length, false), (entry.Name, entry.Size, entry.IsDirectory));
        // Dátum zmeny štandard WebDAV nastaviť nedovoľuje (vie to Nextcloud, skúšobný server nie).
        if (protocol is not (RemoteProtocol.Dav or RemoteProtocol.Davs)) Assert.Equal(new DateTime(2025, 5, 6, 7, 8, 9), entry.Modified.UtcDateTime);

        await remote.RenameAsync(inside, target + "/premenovaný", default);
        Assert.Null(await remote.StatAsync(inside, default));
        Assert.True((await remote.StatAsync(target + "/premenovaný", default))!.IsDirectory);
        await Assert.ThrowsAnyAsync<IOException>(() => remote.ListAsync(target + "/niet", default));

        var down = Path.Combine(_root, "dole");
        Directory.CreateDirectory(down);
        var back = await FileTransfer.CopyAsync(remote, [target + "/premenovaný"], local, down, _ => throw new InvalidOperationException(), null, default);
        Assert.Empty(back.Errors);
        Assert.Equal(data, await File.ReadAllBytesAsync(Path.Combine(down, "premenovaný", "veľký súbor.bin")));

        // Viac výpisov naraz a zrušené čakanie nesmú pripojenia pokaziť.
        using var cancel = new CancellationTokenSource();
        var many = Enumerable.Range(0, 12).Select(i => remote.ListAsync(target, i % 2 == 0 ? cancel.Token : default)).ToList();
        cancel.Cancel();
        foreach (var task in many.Where((_, i) => i % 2 == 1)) Assert.Equal(2, (await task).Count);

        // Zrušené nahrávanie po sebe nič nenechá.
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FileTransfer.CopyAsync(local, [Path.Combine(folder, "vnútri")], remote, target,
            _ => throw new InvalidOperationException(), new Watch(p => { if (p.Bytes > 0) stop.Cancel(); }), stop.Token));
        Assert.DoesNotContain(await remote.ListAsync(target + "/vnútri", default), e => e.Name.EndsWith(LocalFileStore.PartSuffix, StringComparison.Ordinal));

        await FileTransfer.DeleteAsync(remote, [target], null, default);
        Assert.Null(await remote.StatAsync(target, default));
        await connections.DisconnectAsync(address);
    }

    private sealed class Watch(Action<TransferProgress> report) : IProgress<TransferProgress>
    {
        public void Report(TransferProgress value) => report(value);
    }
}
