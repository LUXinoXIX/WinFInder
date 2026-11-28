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
        _ => new DateGroup(0, ""),
    };

    private const long KB = 1024, MB = 1024 * KB, GB = 1024 * MB;

    /// <summary>Skupiny veľkosti od najväčších (ako Finder): priečinky na konci.</summary>
    public static DateGroup SizeGroup(FileSystemItem item)
    {
        if (item.IsDirectory) return new DateGroup(10, "Priečinky");
        return item.Size switch
        {
            >= GB => new DateGroup(0, "Viac ako 1 GB"),
            >= 100 * MB => new DateGroup(1, "100 MB – 1 GB"),
            >= 10 * MB => new DateGroup(2, "10 MB – 100 MB"),
            >= MB => new DateGroup(3, "1 MB – 10 MB"),
            >= 100 * KB => new DateGroup(4, "100 kB – 1 MB"),
            > 0 => new DateGroup(5, "Menej ako 100 kB"),
            _ => new DateGroup(6, "Prázdne"),
        };
    }

    public static string Title(GroupMode mode) => mode switch
    {
        GroupMode.Auto => "Automaticky (podľa dátumu pri radení podľa dátumu)",
        GroupMode.None => "Bez skupín",
        GroupMode.Date => "Dátumu zmeny",
        GroupMode.Kind => "Druhu",
        GroupMode.Size => "Veľkosti",
        _ => "",
    };
}
