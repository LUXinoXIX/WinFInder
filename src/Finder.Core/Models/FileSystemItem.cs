namespace Finder.Core.Models;

/// <summary>Stav súboru v cloude (OneDrive). Zdroj stavov: pozri docs/phase0-spikes.md, spike S6.</summary>
public enum CloudState
{
    None,
    OnlineOnly,
    AvailableLocally,
    AlwaysKeep,
    Syncing,
}

public sealed record FileSystemItem(
    string Name,
    string FullPath,
    bool IsDirectory,
    long Size,
    DateTimeOffset Modified,
    bool IsHidden = false,
    CloudState Cloud = CloudState.None,
    DateTimeOffset? Created = null,
    int Attributes = 0,
    Finder.Core.Navigation.DriveGroup? Drive = null,
    Finder.Core.Navigation.NetworkDevice? Device = null,
    DriveSpace? Space = null)
{
    /// <summary>Počítač v Sieti alebo disk v Tento počítač: ikona zariadenia / disku namiesto priečinka.</summary>
    public bool IsDevice => Device is not null || Drive is not null;

    /// <summary>
    /// Ten istý súbor s nezmeneným obsahom (cesta bez ohľadu na veľkosť písmen, dátum, veľkosť, stav cloudu).
    /// Obnovenie priečinka vytvorí nové inštancie; náhľad sa podľa tohto nespúšťa odznova.
    /// </summary>
    public static bool SameFile(FileSystemItem? a, FileSystemItem? b) =>
        a is not null && b is not null && !a.IsDirectory && !b.IsDirectory
        && string.Equals(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase)
        && a.Modified == b.Modified && a.Size == b.Size && a.Cloud == b.Cloud;
}

/// <summary>Obsadenie disku v Tento počítač (pásik a „X voľných z Y" ako vo Finderi a Prieskumníkovi).</summary>
public sealed record DriveSpace(long Total, long Free)
{
    public long Used => Math.Max(0, Total - Free);

    /// <summary>Podiel obsadeného miesta 0–1.</summary>
    public double UsedFraction => Total <= 0 ? 0 : Math.Clamp((double)Used / Total, 0, 1);

    /// <summary>Málo miesta (pod 10 %, ako červený pásik v Prieskumníkovi).</summary>
    public bool IsLow => Total > 0 && Free < Total / 10;
}
