using System.IO;
using System.Security.Principal;
using Finder.Core.Integration;
using Microsoft.Win32;

namespace Finder.Shell;

/// <summary>
/// Cloudové priečinky na tomto počítači pre sekciu Cloud v ľavom paneli. Len lacné zdroje (register, malé konfiguračné
/// súbory, existencia priečinka), nič zo siete a nič sa nesťahuje. Volať mimo UI vlákna.
/// </summary>
public static class CloudServices
{
    /// <summary>Ukážkové služby pre CI (--demo-drives).</summary>
    public static Func<IReadOnlyList<CloudLocation>>? Override { get; set; }

    public static Task<IReadOnlyList<CloudLocation>> DetectAsync() => Task.Run(Detect);

    public static IReadOnlyList<CloudLocation> Detect()
    {
        if (Override is { } demo) return demo();
        var found = new List<CloudLocation>();
        void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
            }
        }
        Try(() => OneDriveAccounts(found));
        Try(() => SyncRoots(found));
        Try(() => Dropbox(found));
        Try(() => ClientConfig(found, "Nextcloud", CloudService.Nextcloud));
        Try(() => ClientConfig(found, "ownCloud", CloudService.OwnCloud));
        Try(() => VirtualDrives(found));
        Try(() => KnownFolders(found));
        return CloudLocations.Merge(found.Where(l => Exists(l.Path)));
    }

    private static bool Exists(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>HKCU\Software\Microsoft\OneDrive\Accounts\Personal|Business1…: UserFolder, DisplayName (organizácia).</summary>
    private static void OneDriveAccounts(List<CloudLocation> found)
    {
        using var accounts = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts");
        if (accounts is null) return;
        foreach (var name in accounts.GetSubKeyNames())
        {
            using var account = accounts.OpenSubKey(name);
            if (account?.GetValue("UserFolder") is not string folder || folder.Length == 0) continue;
            var business = name.StartsWith("Business", StringComparison.OrdinalIgnoreCase);
            found.Add(new CloudLocation(business ? CloudService.OneDriveBusiness : CloudService.OneDrive,
                CloudLocations.OneDriveTitle(business, account.GetValue("DisplayName") as string), folder));
        }
    }

    /// <summary>
    /// Všeobecne: poskytovatelia Cloud Files API (OneDrive, Dropbox, iCloud, Box, Synology Drive na požiadanie, Proton…)
    /// sú v HKLM\…\Explorer\SyncRootManager; pre aktuálneho používateľa podľa SID v UserSyncRoots.
    /// </summary>
    private static void SyncRoots(List<CloudLocation> found)
    {
        var sid = WindowsIdentity.GetCurrent().User?.Value;
        using var manager = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager");
        if (manager is null || sid is null) return;
        foreach (var id in manager.GetSubKeyNames())
        {
            if (CloudLocations.SyncRootUser(id) is { } user && !user.Equals(sid, StringComparison.OrdinalIgnoreCase)) continue;
            using var root = manager.OpenSubKey(id);
            using var users = root?.OpenSubKey("UserSyncRoots");
            if (users?.GetValue(sid) is not string path || path.Length == 0) continue;
            var service = CloudLocations.Classify(id);
            var display = root?.GetValue("DisplayNameResource") as string;
            var title = service != CloudService.Other ? CloudLocations.DefaultTitle(service)
                : display is { Length: > 0 } d && !d.StartsWith('@') ? d : id.Split('!')[0];
            if (service is CloudService.OneDrive or CloudService.OneDriveBusiness) title = Path.GetFileName(path.TrimEnd('\\'));
            found.Add(new CloudLocation(service, title, path));
        }
    }

    private static void Dropbox(List<CloudLocation> found)
    {
        foreach (var folder in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData })
        {
            var info = Path.Combine(Environment.GetFolderPath(folder), "Dropbox", "info.json");
            if (!File.Exists(info)) continue;
            foreach (var (title, path) in CloudLocations.DropboxPaths(File.ReadAllText(info)))
                found.Add(new CloudLocation(CloudService.Dropbox, title, path));
        }
    }

    private static void ClientConfig(List<CloudLocation> found, string name, CloudService service)
    {
        var cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), name, name.ToLowerInvariant() + ".cfg");
        if (!File.Exists(cfg)) return;
        foreach (var path in CloudLocations.ClientConfigPaths(File.ReadAllText(cfg)))
            found.Add(new CloudLocation(service, CloudLocations.DefaultTitle(service), path));
    }

    /// <summary>Služby ako virtuálna jednotka: Google Drive (G: „Google Drive", priečinok „Môj disk"), pCloud Drive.</summary>
    private static void VirtualDrives(List<CloudLocation> found)
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType is DriveType.Network or DriveType.CDRom || !drive.IsReady) continue;
            var label = drive.VolumeLabel;
            if (label.Contains("Google Drive", StringComparison.OrdinalIgnoreCase))
            {
                var root = drive.RootDirectory.FullName;
                var myDrive = new[] { "My Drive", "Môj disk", "Mein Ablage", "Můj disk" }.Select(n => Path.Combine(root, n)).FirstOrDefault(Directory.Exists);
                found.Add(new CloudLocation(CloudService.GoogleDrive, "Google Drive", myDrive ?? root));
            }
            else if (label.Contains("pCloud", StringComparison.OrdinalIgnoreCase))
            {
                found.Add(new CloudLocation(CloudService.PCloud, "pCloud", drive.RootDirectory.FullName));
            }
        }
    }

    /// <summary>Predvolené priečinky klientov v profile používateľa (služby bez záznamu v registri).</summary>
    private static void KnownFolders(List<CloudLocation> found)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        (CloudService Service, string Path)[] candidates =
        [
            (CloudService.ICloud, Path.Combine(home, "iCloudDrive")),
            (CloudService.SynologyDrive, Path.Combine(home, "SynologyDrive")),
            (CloudService.GoogleDrive, Path.Combine(home, "Google Drive")),
            (CloudService.Box, Path.Combine(home, "Box")),
            (CloudService.Mega, Path.Combine(home, "MEGA")),
            (CloudService.Mega, Path.Combine(documents, "MEGA")),
            (CloudService.Nextcloud, Path.Combine(home, "Nextcloud")),
            (CloudService.OwnCloud, Path.Combine(home, "ownCloud")),
            (CloudService.ProtonDrive, Path.Combine(home, "Proton Drive")),
            (CloudService.Sync, Path.Combine(home, "Sync")),
            (CloudService.Tresorit, Path.Combine(home, "Tresorit")),
            (CloudService.Dropbox, Path.Combine(home, "Dropbox")),
        ];
        foreach (var (service, path) in candidates)
            found.Add(new CloudLocation(service, CloudLocations.DefaultTitle(service), path));
        if (Environment.GetEnvironmentVariable("OneDrive") is { Length: > 0 } oneDrive)
            found.Add(new CloudLocation(CloudService.OneDrive, "OneDrive", oneDrive));
    }
}
