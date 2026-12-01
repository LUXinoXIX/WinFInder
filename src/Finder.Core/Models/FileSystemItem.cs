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
    Finder.Core.Navigation.NetworkDevice? Device = null)
{
    /// <summary>Počítač v Sieti alebo disk v Tento počítač: ikona zariadenia / disku namiesto priečinka.</summary>
    public bool IsDevice => Device is not null || Drive is not null;
}
