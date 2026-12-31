using Finder.Core.Remote;

namespace Finder.Core.Tests;

/// <summary>Server v pamäti: súbory a priečinky podľa cesty (null = priečinok).</summary>
internal sealed class FakeServer
{
    public Dictionary<string, byte[]?> Items { get; } = new(StringComparer.Ordinal) { ["/"] = null };
    public HashSet<string> Links { get; } = new();
    public string Password { get; set; } = "ok";
    public string Fingerprint { get; set; } = "kluc-1";
    public int Connected;
    public int Alive;
    public bool PingOk { get; set; } = true;
    public Func<string, Task>? OnUpload { get; set; }
    public HashSet<string> ReadOnlyFolders { get; } = new();

    public FakeServer Dir(string path) { Items[path] = null; return this; }
    public FakeServer File(string path, string text) { Items[path] = System.Text.Encoding.UTF8.GetBytes(text); return this; }
    public string? Text(string path) => Items.GetValueOrDefault(path) is { } bytes ? System.Text.Encoding.UTF8.GetString(bytes) : null;

    public Task<IRemoteClient> ConnectAsync(RemoteAddress address, RemoteCredentials credentials, string? trusted, CancellationToken token)
    {
        if (trusted != Fingerprint) throw new RemoteIdentityException(Fingerprint);
        if (credentials.Password != Password) throw new RemoteAuthenticationException("zle heslo");
        Connected++;
        Alive++;
        return Task.FromResult<IRemoteClient>(new Client(this));
    }

    private sealed class Client(FakeServer server) : IRemoteClient
    {
        public string HomeDirectory => "/home";
        public Task<bool> PingAsync(CancellationToken token) => Task.FromResult(server.PingOk);
        private static string Parent(string path) => path.LastIndexOf('/') is > 0 and var i ? path[..i] : "/";
        private StoreEntry Entry(string path) => new(path[(path.LastIndexOf('/') + 1)..], path, server.Items[path] is null,
            server.Items[path]?.Length ?? 0, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), server.Links.Contains(path));

        public Task<IReadOnlyList<StoreEntry>> ListAsync(string folder, CancellationToken token) => server.Items.TryGetValue(folder, out var f) && f is null
            ? Task.FromResult<IReadOnlyList<StoreEntry>>(server.Items.Keys.Where(k => k != "/" && Parent(k) == folder).Select(Entry).ToList())
            : throw new FileNotFoundException(folder);
        public Task<StoreEntry?> StatAsync(string path, CancellationToken token) => Task.FromResult(server.Items.ContainsKey(path) ? Entry(path) : null);
        public Task CreateDirectoryAsync(string path, CancellationToken token) { server.Items.Add(path, null); return Task.CompletedTask; }
        public Task DownloadAsync(string path, Stream target, IProgress<long>? progress, CancellationToken token) => target.WriteAsync(server.Items[path]!, token).AsTask();
        public async Task UploadAsync(Stream source, string path, IProgress<long>? progress, CancellationToken token)
        {
            if (server.ReadOnlyFolders.Contains(Parent(path)) && !server.Items.ContainsKey(path)) throw new UnauthorizedAccessException(path);
            server.Items[path] = [];
            if (server.OnUpload is { } hook) await hook(path);
            var buffer = new MemoryStream();
            await source.CopyToAsync(buffer, token);
            server.Items[path] = buffer.ToArray();
        }
        public Task SetModifiedAsync(string path, DateTimeOffset modified, CancellationToken token) => Task.CompletedTask;
        public Task RenameAsync(string from, string to, CancellationToken token)
        {
            if (server.Items.ContainsKey(to)) throw new IOException("existuje");
            foreach (var key in server.Items.Keys.Where(k => k == from || k.StartsWith(from + "/", StringComparison.Ordinal)).ToList())
            {
                server.Items[to + key[from.Length..]] = server.Items[key];
                server.Items.Remove(key);
            }
            return Task.CompletedTask;
        }
        public Task ReplaceAsync(string temporary, string target, CancellationToken token)
        {
            server.Items.Remove(target);
            return RenameAsync(temporary, target, token);
        }
        public Task DeleteFileAsync(string path, CancellationToken token)
        {
            if (!server.Items.ContainsKey(path)) throw new FileNotFoundException(path);
            if (server.Items[path] is null && !server.Links.Contains(path)) throw new IOException("priečinok");
            server.Items.Remove(path);
            return Task.CompletedTask;
        }
        public Task DeleteDirectoryAsync(string path, CancellationToken token)
        {
            if (server.Items.Keys.Any(k => k.StartsWith(path + "/", StringComparison.Ordinal))) throw new IOException("nie je prázdny");
            server.Items.Remove(path);
            return Task.CompletedTask;
        }
        public ValueTask DisposeAsync() { server.Alive--; return ValueTask.CompletedTask; }
    }
}

internal sealed class FakePrompts : IRemotePrompts
{
    public Queue<string?> Passwords { get; } = new(["ok"]);
    public List<string?> Errors { get; } = new();
    public string? Trusted { get; set; } = "kluc-1";
    public bool Confirm { get; set; } = true;
    public List<(string Fingerprint, string? Previous)> Confirmations { get; } = new();

    public Task<RemoteCredentials?> GetCredentialsAsync(RemoteAddress address, string? error)
    {
        Errors.Add(error);
        return Task.FromResult(Passwords.Count > 0 && Passwords.Dequeue() is { } p ? new RemoteCredentials(p) : null);
    }
    public string? TrustedFingerprint(RemoteAddress address) => Trusted;
    public Task<bool> ConfirmIdentityAsync(RemoteAddress address, string fingerprint, string? previous)
    {
        Confirmations.Add((fingerprint, previous));
        if (Confirm) Trusted = fingerprint;
        return Task.FromResult(Confirm);
    }
}
