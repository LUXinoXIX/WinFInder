using System.Text.Json;

namespace Finder.Core.Integration;

/// <summary>Známe cloudové služby (sekcia Cloud v ľavom paneli).</summary>
public enum CloudService
{
    OneDrive,
    OneDriveBusiness,
    Dropbox,
    GoogleDrive,
    ICloud,
    SynologyDrive,
    Box,
    Mega,
    PCloud,
    Nextcloud,
    OwnCloud,
    ProtonDrive,
    Sync,
    Tresorit,
    Other,
}

/// <summary>Priečinok cloudovej služby: služba, názov v paneli, cesta.</summary>
public sealed record CloudLocation(CloudService Service, string Title, string Path);

/// <summary>
/// Rozpoznanie cloudových priečinkov z lacných zdrojov (register SyncRootManager, OneDrive Accounts, info.json Dropboxu,
/// nextcloud.cfg…). Tu je len čistá logika (rozbor a zlúčenie); čítanie registra a súborov je vo Finder.Shell.
/// </summary>
public static class CloudLocations
{
    private static readonly (string Token, CloudService Service)[] Tokens =
    [
        ("onedrive", CloudService.OneDrive),
        ("dropbox", CloudService.Dropbox),
        ("google", CloudService.GoogleDrive),
        ("icloud", CloudService.ICloud),
        ("synology", CloudService.SynologyDrive),
        ("nextcloud", CloudService.Nextcloud),
        ("owncloud", CloudService.OwnCloud),
        ("proton", CloudService.ProtonDrive),
        ("tresorit", CloudService.Tresorit),
        ("pcloud", CloudService.PCloud),
        ("mega", CloudService.Mega),
        ("box", CloudService.Box),
        ("sync.com", CloudService.Sync),
    ];

    /// <summary>Služba podľa ID poskytovateľa („OneDrive!S-1-5-…!Business1|…", „Dropbox!…") alebo názvu.</summary>
    public static CloudService Classify(string idOrName)
    {
        var provider = idOrName.Split('!')[0].ToLowerInvariant();
        foreach (var (token, service) in Tokens)
            if (provider.Contains(token, StringComparison.Ordinal))
                return service == CloudService.OneDrive && idOrName.Contains("!Business", StringComparison.OrdinalIgnoreCase)
                    ? CloudService.OneDriveBusiness : service;
        return provider == "sync" ? CloudService.Sync : CloudService.Other;
    }

    /// <summary>Používateľ, ktorému patrí záznam SyncRootManager (druhá časť ID), alebo null.</summary>
    public static string? SyncRootUser(string id) => id.Split('!') is { Length: >= 2 } parts ? parts[1] : null;

    public static string DefaultTitle(CloudService service) => service switch
    {
        CloudService.OneDrive => "OneDrive",
        CloudService.OneDriveBusiness => "OneDrive",
        CloudService.Dropbox => "Dropbox",
        CloudService.GoogleDrive => "Google Drive",
        CloudService.ICloud => "iCloud Drive",
        CloudService.SynologyDrive => "Synology Drive",
        CloudService.Box => "Box",
        CloudService.Mega => "MEGA",
        CloudService.PCloud => "pCloud",
        CloudService.Nextcloud => "Nextcloud",
        CloudService.OwnCloud => "ownCloud",
        CloudService.ProtonDrive => "Proton Drive",
        CloudService.Sync => "Sync",
        CloudService.Tresorit => "Tresorit",
        _ => "Cloud",
    };

    /// <summary>„OneDrive – Firma s.r.o." pre firemný účet (názov organizácie z registra OneDrive).</summary>
    public static string OneDriveTitle(bool business, string? organization) =>
        business && !string.IsNullOrWhiteSpace(organization) ? $"OneDrive – {organization.Trim()}" : "OneDrive";

    /// <summary>Priečinky z %LOCALAPPDATA%\Dropbox\info.json („personal", „business").</summary>
    public static List<(string Title, string Path)> DropboxPaths(string infoJson)
    {
        var result = new List<(string, string)>();
        try
        {
            using var doc = JsonDocument.Parse(infoJson);
            foreach (var account in doc.RootElement.EnumerateObject())
            {
                if (account.Value.ValueKind != JsonValueKind.Object || !account.Value.TryGetProperty("path", out var path)
                    || path.GetString() is not { Length: > 0 } folder) continue;
                var title = account.Name == "business" ? "Dropbox – " + (account.Value.TryGetProperty("team_name", out var team) && team.GetString() is { Length: > 0 } t ? t : "Business") : "Dropbox";
                result.Add((title, folder));
            }
        }
        catch (JsonException)
        {
        }
        return result;
    }

    /// <summary>Priečinky z nextcloud.cfg / owncloud.cfg (riadky „0\Folders\1\localPath=C:/Users/m/Nextcloud/").</summary>
    public static List<string> ClientConfigPaths(string cfg)
    {
        var result = new List<string>();
        foreach (var raw in cfg.Split('\n'))
        {
            var line = raw.Trim();
            var eq = line.IndexOf('=');
            if (eq < 0 || !line[..eq].EndsWith(@"\localPath", StringComparison.OrdinalIgnoreCase)) continue;
            var path = line[(eq + 1)..].Trim().Replace('/', '\\').TrimEnd('\\');
            if (path.Length > 2) result.Add(path);
        }
        return result;
    }

    /// <summary>Každý priečinok raz (prvý zdroj vyhráva), zoradené podľa názvu; OneDrive vždy prvý ako vo Windows.</summary>
    public static List<CloudLocation> Merge(IEnumerable<CloudLocation> found)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<CloudLocation>();
        foreach (var location in found)
        {
            if (string.IsNullOrWhiteSpace(location.Path)) continue;
            var key = location.Path.Length > 3 ? location.Path.TrimEnd('\\') : location.Path;
            if (seen.Add(key)) result.Add(location);
        }
        return result
            .OrderBy(l => l.Service is CloudService.OneDrive or CloudService.OneDriveBusiness ? 0 : 1)
            .ThenBy(l => l.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
