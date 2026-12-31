using Finder.Core.Remote;

namespace Finder.Remote;

/// <summary>Vytvorí pripojenie podľa protokolu. Neznámy server skončí <see cref="RemoteIdentityException"/> skôr, než sa pošle heslo.</summary>
public static class RemoteClients
{
    public static async Task<IRemoteClient> ConnectAsync(RemoteAddress address, RemoteCredentials credentials, string? trustedFingerprint, CancellationToken token) =>
        address.Protocol == RemoteProtocol.Sftp
            ? await SftpRemoteClient.ConnectAsync(address, credentials, trustedFingerprint, token).ConfigureAwait(false)
            : await FtpRemoteClient.ConnectAsync(address, credentials, trustedFingerprint, token).ConfigureAwait(false);

    internal static RemoteConnectionException Unreachable(RemoteAddress address, Exception inner) =>
        new(F("Na server {0} sa nepodarilo pripojiť: {1}", address.Host, inner.Message), inner);
}
