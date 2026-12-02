namespace Finder.Core.Navigation;

/// <summary>Skupina v ľavom paneli, do ktorej patrí jednotka.</summary>
public enum DriveGroup
{
    /// <summary>„Tento počítač": pevné interné disky.</summary>
    ThisPc,
    /// <summary>„Sieť": namapované jednotky a zdieľané priečinky (UNC).</summary>
    Network,
    /// <summary>„Vysúvateľné médiá": USB, CD/DVD, pamäťové karty, externé SSD.</summary>
    Removable,
    /// <summary>„Sieťové umiestnenia" z Prieskumníka: cesta UNC bez písmena jednotky (len v Tento počítač).</summary>
    NetworkLocation,
}

/// <summary>Druh jednotky nezávislý od Windows (zodpovedá System.IO.DriveType).</summary>
public enum DriveKind { Unknown, NoRootDirectory, Removable, Fixed, Network, CDRom, Ram }

/// <summary>Rozdelenie jednotiek do skupín ľavého panela (ako vo Finderi: lokálne / sieť / vysúvateľné).</summary>
public static class DriveGroups
{
    /// <param name="kind">Druh jednotky.</param>
    /// <param name="externalBus">Pevný disk pripojený cez USB / SD / MMC (externé SSD, čítačka kariet).</param>
    public static DriveGroup? Classify(DriveKind kind, bool externalBus) => kind switch
    {
        DriveKind.Network => DriveGroup.Network,
        DriveKind.Removable or DriveKind.CDRom => DriveGroup.Removable,
        DriveKind.Fixed or DriveKind.Ram => externalBus ? DriveGroup.Removable : DriveGroup.ThisPc,
        _ => null,
    };

    /// <summary>Koreň zdieľaného priečinka z UNC cesty: <c>\\server\share\a\b</c> → <c>\\server\share</c>. Inak null.</summary>
    public static string? UncShareRoot(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Length < 5) return null;
        var normalized = path.Replace('/', '\\');
        if (!normalized.StartsWith(@"\\", StringComparison.Ordinal) || normalized.StartsWith(@"\\?\", StringComparison.Ordinal)
            || normalized.StartsWith(@"\\.\", StringComparison.Ordinal)) return null;
        var parts = normalized[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $@"\\{parts[0]}\{parts[1]}" : null;
    }

    /// <summary>Názov zdieľaného priečinka ako v Prieskumníkovi: <c>\\Mac\Home</c> → „Home (\\Mac)".</summary>
    public static string ShareTitle(string shareRoot)
    {
        var parts = shareRoot.TrimStart('\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $@"{parts[1]} (\\{parts[0]})" : shareRoot;
    }

    /// <summary>Názov zdieľaného priečinka bez servera: <c>\\enas\nav_objednavky</c> → „nav_objednavky" (cesta je v tooltipe).</summary>
    public static string ShareName(string shareRoot)
    {
        var parts = shareRoot.TrimStart('\\', '/').Split('\\', '/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? parts[^1] : shareRoot;
    }

    /// <summary>
    /// Sieťová jednotka v bočnom paneli a v „Tento počítač": ako pevný disk „Windows (C:)", teda názov zdieľaného
    /// priečinka a písmeno („nav_objednavky (T:)"), bez cesty k serveru (tá je v tooltipe a náhľade).
    /// Bez známej sieťovej cesty sa použije <paramref name="fallback"/> (názov zo Shellu).
    /// </summary>
    public static string NetworkDriveTitle(string driveRoot, string? remotePath, string fallback)
    {
        var letter = driveRoot.TrimEnd('\\', '/');
        if (string.IsNullOrWhiteSpace(remotePath)) return fallback;
        return $"{ShareName(remotePath.TrimEnd('\\', '/'))} ({letter})";
    }
}
