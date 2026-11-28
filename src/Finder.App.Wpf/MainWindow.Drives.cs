using System.IO;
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
        GlyphNetworkDrive = "\uE8CE", GlyphRemovable = "\uE88E";

    private sealed record SidebarDrive(DriveGroup Group, string Glyph, string Title, string Path, string? ToolTip);

    private static readonly Dictionary<string, string> DisplayNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Názov ako v Prieskumníkovi, napr. „vsetko on 'Mac' (W:)"; uložený, lebo shell môže byť pomalý.</summary>
    private static string ShellName(string path, Func<string> fallback, bool cache = true)
    {
        lock (DisplayNames)
        {
            if (cache && DisplayNames.TryGetValue(path, out var cached)) return cached;
        }
        var name = Drives.DisplayName(path) ?? fallback();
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
                if (group == DriveGroup.Network && Drives.RemotePath(root) is { } remote)
                {
                    mappedShares.Add(remote.TrimEnd('\\'));
                    toolTip = $"{remote} ({root.TrimEnd('\\')})";
                }
                var glyph = group switch { DriveGroup.Network => GlyphNetworkDrive, DriveGroup.Removable => GlyphRemovable, _ => GlyphDisk };
                result.Add(new SidebarDrive(group, glyph, ShellName(root, () => DriveLabel(drive), cache: group != DriveGroup.Removable), root, toolTip));   // vymeniteľné médium môže mať po výmene iný názov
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
            result.Add(new SidebarDrive(DriveGroup.Network, GlyphNetworkDrive, ShellName(share, () => DriveGroups.ShareTitle(share)), share, share));
        }
        return result;
    }

    /// <summary>Ukážkové jednotky pre CI (tam nie je sieť ani USB); ukazujú na podpriečinky otvoreného priečinka.</summary>
    private static List<SidebarDrive> DemoDrives(string target) => new()
    {
        new(DriveGroup.ThisPc, GlyphDisk, "Lokálny disk (C:)", target, @"C:\"),
        new(DriveGroup.Network, GlyphNetworkDrive, "vsetko on 'Mac' (W:)", Path.Combine(target, "Fotky"), @"\\Mac\vsetko (W:)"),
        new(DriveGroup.Network, GlyphNetworkDrive, "Dropbox on 'Mac' (X:)", Path.Combine(target, "Hudba"), @"\\Mac\Dropbox (X:)"),
        new(DriveGroup.Network, GlyphNetworkDrive, @"Home (\\Mac)", Path.Combine(target, "Školenia"), @"\\Mac\Home"),
        new(DriveGroup.Removable, GlyphRemovable, "USB disk (E:)", Path.Combine(target, "Účtovníctvo"), @"E:\"),
        new(DriveGroup.Removable, GlyphRemovable, "Jednotka DVD RW (F:)", Path.Combine(target, "Projekty"), @"F:\"),
        new(DriveGroup.Removable, GlyphRemovable, "SD karta (G:)", Path.Combine(target, "Projekty", "Finder pre Windows"), @"G:\"),
    };

    private void AddDriveGroups()
    {
        var demoTarget = App.Options.StartPath is { } start && Directory.Exists(start) ? start : null;
        var drives = App.Options.DemoDrives && demoTarget is not null ? DemoDrives(demoTarget) : CollectDrives();

        AddEntry(GlyphThisPc, "Tento počítač", null);   // virtuálne miesto, zatiaľ len nadpis diskov
        foreach (var d in Ordered(drives, DriveGroup.ThisPc, GroupPc))
            AddEntry(d.Glyph, d.Title, d.Path, indent: true, toolTip: d.ToolTip, group: GroupPc);

        // Sieť: vždy (klik otvorí sieťové okolie v Prieskumníkovi), pod ňou namapované jednotky a shary.
        AddEntry(GlyphNetwork, "Sieť", null, onClick: () => ShellPlaces.Open(ShellPlaces.Network),
            toolTip: "Sieť (otvorí sa v Prieskumníkovi)");
        foreach (var d in Ordered(drives, DriveGroup.Network, GroupNetwork))
            AddEntry(d.Glyph, d.Title, d.Path, indent: true, toolTip: d.ToolTip, group: GroupNetwork);

        // Vysúvateľné médiá: len keď je niečo pripojené (USB, CD/DVD, karta, externé SSD).
        var removable = Ordered(drives, DriveGroup.Removable, GroupRemovable);
        if (removable.Count == 0) return;
        AddEntry(GlyphRemovable, "Vysúvateľné médiá", null);
        foreach (var d in removable)
            AddEntry(d.Glyph, d.Title, d.Path, indent: true, toolTip: d.ToolTip, group: GroupRemovable);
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
