namespace Finder.Core.Archives;

/// <summary>
/// „Mark of the Web" ako v Prieskumníkovi: súbory rozbalené z archívu stiahnutého z internetu dostanú rovnakú
/// značku (alternatívny prúd Zone.Identifier), takže Windows pri spustení ukáže výzvu SmartScreen / „Odomknúť"
/// rovnako, ako keby ich rozbalil Prieskumník. Mimo Windowsu (testy) sa nič nečíta ani nezapisuje.
/// </summary>
public static class MarkOfTheWeb
{
    private const string Stream = ":Zone.Identifier";

    /// <summary>Obsah Zone.Identifier archívu, alebo null (archív nemá značku, iný systém súborov).</summary>
    public static string? Read(string path)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            return File.Exists(path + Stream) ? File.ReadAllText(path + Stream) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Značka pre rozbalený súbor: ako Windows len pre zónu Internet (3) a Obmedzené (4), s odkazom na archív
    /// (ReferrerUrl). Null = neznačiť (miestny súbor, intranet, dôveryhodné lokality).
    /// </summary>
    public static string? ForExtracted(string? archiveZone, string archivePath)
    {
        if (archiveZone is null) return null;
        int? zone = null;
        string? host = null;
        foreach (var raw in archiveZone.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("ZoneId=", StringComparison.OrdinalIgnoreCase) && int.TryParse(line[7..], out var id)) zone = id;
            else if (line.StartsWith("HostUrl=", StringComparison.OrdinalIgnoreCase)) host = line[8..];
        }
        if (zone is not (3 or 4)) return null;
        var text = $"[ZoneTransfer]\r\nZoneId={zone}\r\nReferrerUrl={archivePath}\r\n";
        if (host is { Length: > 0 }) text += $"HostUrl={host}\r\n";
        return text;
    }

    /// <summary>Zapíše značku na rozbalený súbor (chyby ignoruje: FAT32 / exFAT USB kľúč prúdy nemá).</summary>
    public static void Write(string path, string? zone)
    {
        if (zone is null || !OperatingSystem.IsWindows()) return;
        try
        {
            File.WriteAllText(path + Stream, zone);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
        }
    }
}
