using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Core.Remote;

namespace Finder.Core.Tests;

public sealed class RemoteConnectionsTests
{
    private static readonly RemoteAddress Address = new(RemoteProtocol.Sftp, "server", 22, "a");

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task Connection_IsReused_AndPasswordAskedOnce()
    {
        var (server, prompts) = (new FakeServer(), new FakePrompts());
        var store = new RemoteConnections(server.ConnectAsync, prompts).StoreFor(Address);
        await store.ListAsync("/", default);
        await store.ListAsync("/", default);
        Assert.Equal(1, server.Connected);
        Assert.Single(prompts.Errors);
    }

    [Fact]
    public async Task WrongPassword_AsksAgainWithReason()
    {
        var (server, prompts) = (new FakeServer(), new FakePrompts());
        prompts.Passwords.Clear();
        prompts.Passwords.Enqueue("zle");
        prompts.Passwords.Enqueue("ok");
        await new RemoteConnections(server.ConnectAsync, prompts).StoreFor(Address).ListAsync("/", default);
        Assert.Equal(new[] { null, "zle heslo" }, prompts.Errors);
    }

    [Fact]
    public async Task CancelledPassword_CancelsOperation()
    {
        var (server, prompts) = (new FakeServer(), new FakePrompts());
        prompts.Passwords.Clear();
        var connections = new RemoteConnections(server.ConnectAsync, prompts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connections.StoreFor(Address).ListAsync("/", default));
        Assert.False(connections.IsConnected(Address));
    }

    [Fact]
    public async Task ChangedServerKey_IsShown_AndRejectionStopsConnecting()
    {
        var (server, prompts) = (new FakeServer { Fingerprint = "kluc-2" }, new FakePrompts { Confirm = false });
        var store = new RemoteConnections(server.ConnectAsync, prompts).StoreFor(Address);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ListAsync("/", default));
        Assert.Equal(("kluc-2", "kluc-1"), Assert.Single(prompts.Confirmations));
        Assert.Equal(0, server.Connected);
    }

    [Fact]
    public async Task DeadIdleConnection_IsReplaced()
    {
        var (server, clock) = (new FakeServer(), new Clock());
        var store = new RemoteConnections(server.ConnectAsync, new FakePrompts(), clock).StoreFor(Address);
        await store.ListAsync("/", default);
        clock.Now += TimeSpan.FromMinutes(10);
        server.PingOk = false;
        await store.ListAsync("/", default);
        Assert.Equal((2, 1), (server.Connected, server.Alive));
    }

    [Fact]
    public async Task Disconnect_ClosesAndForgetsPassword()
    {
        var (server, prompts) = (new FakeServer(), new FakePrompts());
        prompts.Passwords.Enqueue("ok");
        var connections = new RemoteConnections(server.ConnectAsync, prompts);
        await connections.StoreFor(Address).ListAsync("/", default);
        await connections.DisconnectAsync(Address);
        Assert.Equal(0, server.Alive);
        Assert.False(connections.IsConnected(Address));
        await connections.StoreFor(Address).ListAsync("/", default);
        Assert.Equal(2, prompts.Errors.Count);
    }

    [Fact]
    public async Task Navigator_OpensColumnsOnServer()
    {
        var server = new FakeServer().Dir("/home").Dir("/home/web").File("/home/web/index.html", "x").File("/home/.skryte", "x");
        var nav = new ColumnNavigator(new RemoteFolderProvider(new FakeFolderProvider(), new RemoteConnections(server.ConnectAsync, new FakePrompts())));
        await nav.OpenAsync(@"sftp:\a@server\home\web", @"sftp:\a@server\home");
        Assert.Equal(new[] { @"sftp:\a@server\home", @"sftp:\a@server\home\web" }, nav.Columns.Select(c => c.Path));
        Assert.Equal("web", nav.Columns[0].Selected?.Name);
        Assert.Single(nav.Columns[0].Items);
        FileSystemItem file = Assert.Single(nav.Columns[1].Items);
        Assert.Equal(@"sftp:\a@server\home\web\index.html", file.FullPath);
        await nav.GoUpAsync();
        await nav.GoUpAsync();
        Assert.Equal(@"sftp:\a@server", nav.CurrentPath);
        Assert.False(nav.CanGoUp);
    }

    [Fact]
    public async Task Refresh_KeepsSelection_WhenNamesDifferOnlyInCase()
    {
        var server = new FakeServer().File("/README", "1").File("/readme", "2");
        var nav = new ColumnNavigator(new RemoteFolderProvider(new FakeFolderProvider(), new RemoteConnections(server.ConnectAsync, new FakePrompts())));
        await nav.OpenAsync(@"sftp:\a@server");
        foreach (var item in nav.Columns[0].Items.ToList())
        {
            await nav.SelectAsync(0, item);
            await nav.RefreshAsync();
            Assert.Equal(item.Name, nav.Columns[0].Selected?.Name);
        }
    }
}
