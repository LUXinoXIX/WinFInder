using System.IO;
using Finder.Core.Models;
using Finder.Core.Navigation;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Jednotky v ľavom paneli v troch skupinách (ako vo Finderi): Tento počítač (interné disky),
/// Sieť (namapované jednotky a zdieľané priečinky) a Vysúvateľné médiá (len keď je niečo pripojené).
/// </summary>
public partial class MainWindow
{
    private const int WmDeviceChange = 0x0219;
    private const string GlyphThisPc = "\uE977", GlyphDisk = "\uEDA2", GlyphNetwork = "\uE968",
        GlyphNetworkDrive = "\uE8CE", GlyphRemovable = "\uE88E", GlyphNetworkLocation = "\uE8B7";

    /// <param name="Location">Sieťové umiestnenie z Prieskumníka: existencia sa neoveruje (nedostupný server by zdržal panel).</param>
    private sealed record SidebarDrive(DriveGroup Group, string Glyph, string Title, string Path, string? ToolTip, bool Location = false);

    private static readonly Dictionary<string, string> DisplayNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Názov ako v Prieskumníkovi, napr. „vsetko on 'Mac' (W:)"; uložený, lebo shell môže byť pomalý.</summary>
    private static string ShellName(string path, Func<string> fallback, bool cache = true)
    {
        lock (DisplayNames)
        {
            if (cache && DisplayNames.TryGetValue(path, out var cached)) return cached;
        }
        var name = Ltr(Drives.DisplayName(path) ?? fallback());
        lock (DisplayNames) DisplayNames[path] = name;
        return name;
    }

    private static List<SidebarDrive> CollectDrives()
    {
        var result = new List<SidebarDrive>();
        var mappedShares = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch (IOException)
        {
            drives = Array.Empty<DriveInfo>();
        }

        foreach (var drive in drives)
        {
            try
            {
                if (!drive.IsReady) continue;
                var root = drive.RootDirectory.FullName;
                var kind = (DriveKind)(int)drive.DriveType;
                var external = drive.DriveType == DriveType.Fixed && Drives.IsExternalBus(root);
                if (DriveGroups.Classify(kind, external) is not { } group) continue;

                string? toolTip = root;
                string? name = null;
                if (group == DriveGroup.Network && Drives.RemotePath(root) is { } remote)
                {
                    mappedShares.Add(remote.TrimEnd('\\'));
                    // „nav_objednavky (T:)" ako „Windows (C:)"; celá cesta k serveru len v tooltipe.
                    toolTip = remote.TrimEnd('\\');
                    name = Ltr(DriveGroups.NetworkDriveTitle(root, remote, root));
                }
                var glyph = group switch { DriveGroup.Network => GlyphNetworkDrive, DriveGroup.Removable => GlyphRemovable, _ => GlyphDisk };
                name ??= ShellName(root, () => DriveLabel(drive), cache: group != DriveGroup.Removable);   // vymeniteľné médium môže mať po výmene iný názov
                result.Add(new SidebarDrive(group, glyph, name, root, toolTip));   // vymeniteľné médium môže mať po výmene iný názov
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        // Zdieľané priečinky bez písmena, ktoré systém už používa (napr. Dokumenty na \\Mac\Home v Parallels).
        var known = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            KnownFolders.GetPath(KnownFolders.Downloads),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        foreach (var share in known.Select(DriveGroups.UncShareRoot).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (mappedShares.Contains(share)) continue;
            result.Add(new SidebarDrive(DriveGroup.Network, GlyphNetworkDrive, DriveGroups.ShareName(share), share, share));
            mappedShares.Add(share);
        }

        // Sieťové umiestnenia z Prieskumníka („Pridať sieťové umiestnenie"): cesta UNC bez písmena jednotky.
        foreach (var location in NetworkLocations.Read())
        {
            if (!mappedShares.Add(location.Path)) continue;   // už je ako namapovaná jednotka
            result.Add(new SidebarDrive(DriveGroup.Network, GlyphNetworkLocation, Ltr(location.Name), location.Path, location.Path, Location: true));
        }
        return result;
    }

    /// <summary>Ukážkové jednotky pre CI (tam nie je sieť ani USB); ukazujú na podpriečinky otvoreného priečinka.</summary>
    private static List<SidebarDrive> DemoDrives(string target) => new()
    {
        new(DriveGroup.ThisPc, GlyphDisk, Ltr("Windows (C:)"), target, @"C:\"),
        new(DriveGroup.ThisPc, GlyphDisk, Ltr("Dáta (D:)"), Path.Combine(target, "Projekty", "Marketing"), @"D:\"),
        new(DriveGroup.Network, GlyphNetworkDrive, Ltr(DriveGroups.NetworkDriveTitle(@"T:\", @"\\enas.eis.local\nav_objednavky", "")), Path.Combine(target, "Fotky"), @"\\enas.eis.local\nav_objednavky"),
        new(DriveGroup.Network, GlyphNetworkDrive, Ltr(DriveGroups.NetworkDriveTitle(@"U:\", @"\\enas.eis.local\nav_faktury", "")), Path.Combine(target, "Hudba"), @"\\enas.eis.local\nav_faktury"),
        new(DriveGroup.Network, GlyphNetworkDrive, DriveGroups.ShareName(@"\\Mac\Home"), Path.Combine(target, "Školenia"), @"\\Mac\Home"),
        new(DriveGroup.Removable, GlyphRemovable, Ltr("USB disk (E:)"), Path.Combine(target, "Účtovníctvo"), @"E:\"),
        new(DriveGroup.Removable, GlyphRemovable, Ltr("Jednotka DVD RW (F:)"), Path.Combine(target, "Projekty"), @"F:\"),
        new(DriveGroup.Removable, GlyphRemovable, Ltr("SD karta (G:)"), Path.Combine(target, "Projekty", "Finder pre Windows"), @"G:\"),
        // Sieťové umiestnenie (Prieskumník → Pridať sieťové umiestnenie), bez písmena jednotky.
        new(DriveGroup.Network, GlyphNetworkLocation, "Zdieľané projekty", Path.Combine(target, "Projekty"), @"\\enas.eis.local\projekty", Location: true),
    };

    /// <summary>Disky pre ľavý panel (ukážkové v --demo-drives). Volá sa raz pri každom prestavaní panela.</summary>
    private List<SidebarDrive> SidebarDrives()
    {
        var demoTarget = App.Options.DemoRoot is { } demoRoot && Directory.Exists(demoRoot) ? Path.GetFullPath(demoRoot)
            : App.Options.StartPath is { } start && Directory.Exists(start) ? start : null;
        var drives = App.Options.DemoDrives && demoTarget is not null ? DemoDrives(demoTarget) : CollectDrives();
        if (App.Options.DemoDrives && demoTarget is not null)
        {
            // Aj „Tento počítač" ukáže ukážkové disky (skupiny Pevné / Sieťové / Vysúvateľné).
            // Ukážkové obsadenie (GB): C:, D:, T:, U:, Home, E:, F:, G:; T: má málo miesta (červený pásik).
            (long Total, long Free)[] space = [(512, 87), (2000, 1240), (4000, 310), (4000, 2150), (1000, 600), (64, 51), (5, 0), (128, 30)];
            const long Gb = 1L << 30;
            var demo = drives.Select((d, i) => new FileSystemItem(d.Title, d.Path, true, 0, DateTimeOffset.Now, Drive: d.Location ? DriveGroup.NetworkLocation : d.Group,
                Space: i < space.Length ? new DriveSpace(space[i].Total * Gb, space[i].Free * Gb) : null)).ToList();
            foreach (var d in drives.Where(d => d.Group == DriveGroup.Network && d.ToolTip is not null))
                VirtualFolderProvider.NetworkPaths[d.Path] = d.ToolTip!;
            VirtualFolderProvider.ThisPcOverride = () => demo.Where(i => !i.Name.StartsWith("Home")).ToList();
            // Sieť: ukážkové počítače a zariadenia (PC, Mac, NAS, TV…), ukazujú na podpriečinky.
            var target = demoTarget;
            VirtualFolderProvider.NetworkOverride = () => new[] { "DESKTOP-UCTOVNICTVO", "enas.eis.local", "Mac", "MacBook-Pro-Martin", "Samsung-TV", "SRV-FILE01" }
                .Select((name, i) => new FileSystemItem(name, Path.Combine(target, i % 2 == 0 ? "Fotky" : "Hudba"), true, 0, DateTimeOffset.MinValue))
                .ToList();
        }
        return drives;
    }

    /// <summary>Tento počítač a pevné disky (v sekcii Miesta).</summary>
    private void AddPcDrives(List<SidebarDrive> drives)
    {
        AddPlaceMenu(AddEntry(GlyphThisPc, T("Tento počítač"), VirtualPlaces.ThisPc, toolTip: T("Všetky disky")));
        foreach (var d in Ordered(drives, DriveGroup.ThisPc, GroupPc))
            AddEntry(d.Glyph, d.Title, d.Path, indent: true, toolTip: d.ToolTip, group: GroupPc);

    }

    /// <summary>Samostatná sekcia Vysúvateľné médiá: len keď je niečo pripojené (USB, CD/DVD, karta, externé SSD).</summary>
    private void AddRemovableSection(List<SidebarDrive> drives)
    {
        var removable = Ordered(drives, DriveGroup.Removable, GroupRemovable);
        if (removable.Count == 0) return;
        AddHeader(T("Vysúvateľné médiá"), SectionRemovable);
        foreach (var d in removable)
        {
            var root = DriveLetterRoot(d) ?? d.Path;
            var button = AddEntry(d.Glyph, d.Title, d.Path, toolTip: d.ToolTip, group: GroupRemovable,
                trailing: EjectButton(T("Vysunúť"), () => _ = EjectDriveAsync(root)));
            if (button is not null) AddDriveMenu(button, d.Path, root, network: false);
        }

    }

    /// <summary>
    /// Samostatná sekcia Sieť: najprv sieťové umiestnenia a zdieľané priečinky bez písmena, potom namapované jednotky
    /// s písmenom (ťahaním sa dá zmeniť), Počítače v sieti vždy naspodku.
    /// </summary>
    private void AddNetworkSection(List<SidebarDrive> drives)
    {
        AddHeader(T("Sieť"), SectionNetwork);
        var network = drives.Where(d => d.Group == DriveGroup.Network).Concat(SidebarServers()).OrderBy(d => d.Location || DriveLetterRoot(d) is null ? 0 : 1).ToList();
        foreach (var d in Ordered(network, DriveGroup.Network, GroupNetwork))
        {
            if (Finder.Core.Remote.RemotePath.IsRemote(d.Path))
            {
                if (AddEntry(d.Glyph, d.Title, d.Path, toolTip: d.ToolTip, group: GroupNetwork, mustExist: false) is { } server) AddServerMenu(server, d.Path);
                continue;
            }
            // Namapovaná jednotka (T:) sa dá odpojiť; zdieľaný priečinok bez písmena (\\Mac\Home) nie.
            var letter = DriveLetterRoot(d);
            var button = AddEntry(d.Glyph, d.Title, d.Path, toolTip: d.ToolTip, group: GroupNetwork, mustExist: !d.Location,
                trailing: letter is null ? null : EjectButton(T("Odpojiť sieťovú jednotku"), () => _ = DisconnectDriveAsync(letter)));
            if (button is not null) AddDriveMenu(button, d.Path, letter, network: true);
            // Dlhé názvy zdieľaných priečinkov: ⏏ len pod myšou, inak by sa názov skracoval.
            if (button is not null && letter is not null) ShowTrailingOnHover(button);
        }
        AddPlaceMenu(AddEntry(GlyphNetwork, T("Počítače v sieti"), VirtualPlaces.Network, toolTip: T("Počítače a zdieľané priečinky v sieti")));
    }

    /// <summary>Jednotky skupiny v poradí, ktoré si používateľ nastavil ťahaním.</summary>
    private static List<SidebarDrive> Ordered(List<SidebarDrive> drives, DriveGroup group, string orderKey)
    {
        var byPath = drives.Where(d => d.Group == group).GroupBy(d => d.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return Finder.Core.Sidebar.SidebarLists.Apply(byPath.Keys, App.Settings.SidebarOrder.GetValueOrDefault(orderKey))
            .Select(k => byPath[k]).ToList();
    }

    /// <summary>WM_DEVICECHANGE: pripojenie / odpojenie USB, CD, sieťovej jednotky → prestavať panel.</summary>
    private void OnDeviceChange()
    {
        if (App.Options.DemoDrives) return;
        // Systém posiela viac správ za sebou; skontrolovať až po krátkej chvíli.
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(500);
            if (DriveSignature() != _driveSignature) BuildSidebar();
        });
    }
}
