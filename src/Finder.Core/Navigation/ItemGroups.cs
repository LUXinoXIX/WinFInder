using Finder.Core.Models;

namespace Finder.Core.Navigation;

/// <summary>Zoskupenie položiek (Finder: Zobraziť → Použiť skupiny). Auto = podľa dátumu, keď sa radí podľa dátumu.</summary>
public enum GroupMode
{
    Auto,
    None,
    Date,
    Kind,
    Size,
    /// <summary>„Tento počítač": Pevné disky, Sieťové jednotky, Vysúvateľné médiá (vždy, nedá sa vypnúť).</summary>
    Drive,
}

public static class ItemGroups
{
    /// <summary>Skutočné zoskupenie pre zvolený režim a radenie.</summary>
    public static GroupMode Effective(GroupMode mode, SortField sort) =>
        mode == GroupMode.Auto ? sort == SortField.Modified ? GroupMode.Date : GroupMode.None : mode;

    /// <summary>Skupina položky. Menší <see cref="DateGroup.Rank"/> = skôr v zozname (pri vzostupnom poradí).</summary>
    public static DateGroup Of(FileSystemItem item, GroupMode mode, DateTime nowLocal) => mode switch
    {
        GroupMode.Date => DateGroups.Of(item.Modified, nowLocal),
        GroupMode.Kind => new DateGroup((int)FileKinds.Of(item), FileKinds.Title(FileKinds.Of(item))),
        GroupMode.Size => SizeGroup(item),
        GroupMode.Drive => DriveGroupOf(item),
        _ => new DateGroup(0, ""),
    };

    public static DateGroup DriveGroupOf(FileSystemItem item) => item.Drive switch
    {
        DriveGroup.ThisPc => new DateGroup(0, T("Pevné disky")),
        DriveGroup.Removable => new DateGroup(1, T("Vysúvateľné médiá")),
        DriveGroup.Network => new DateGroup(2, T("Sieťové jednotky")),
        DriveGroup.NetworkLocation => new DateGroup(3, T("Sieťové umiestnenia")),
        _ => new DateGroup(4, ""),
    };

    /// <summary>Položky „Tento počítač" (disky): zoskupiť vždy, ak sú to len disky.</summary>
    public static bool AreDrives(IReadOnlyList<FileSystemItem> items) => items.Count > 0 && items.All(i => i.Drive is not null);

    /// <summary>Poradie diskov: Pevné, Sieťové, Vysúvateľné; v skupine abecedne podľa názvu.</summary>
    public static IReadOnlyList<FileSystemItem> SortDrives(IEnumerable<FileSystemItem> drives) =>
        drives.OrderBy(d => DriveGroupOf(d).Rank).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    private const long KB = 1024, MB = 1024 * KB, GB = 1024 * MB;

    /// <summary>Skupiny veľkosti od najväčších (ako Finder): priečinky na konci.</summary>
    public static DateGroup SizeGroup(FileSystemItem item)
    {
        if (item.IsDirectory) return new DateGroup(10, T("Priečinky"));
        return item.Size switch
        {
            >= GB => new DateGroup(0, T("Viac ako 1 GB")),
            >= 100 * MB => new DateGroup(1, T("100 MB – 1 GB")),
            >= 10 * MB => new DateGroup(2, T("10 MB – 100 MB")),
            >= MB => new DateGroup(3, T("1 MB – 10 MB")),
            >= 100 * KB => new DateGroup(4, T("100 kB – 1 MB")),
            > 0 => new DateGroup(5, T("Menej ako 100 kB")),
            _ => new DateGroup(6, T("Prázdne")),
        };
    }

    public static string Title(GroupMode mode) => mode switch
    {
        GroupMode.Auto => T("Automaticky (Dnes, Včera… pri radení podľa dátumu)"),
        GroupMode.None => T("Bez skupín"),
        GroupMode.Date => T("Dátumu zmeny"),
        GroupMode.Kind => T("Druhu"),
        GroupMode.Size => T("Veľkosti"),
        _ => "",
    };
}
