using Finder.Core.Models;

namespace Finder.Core.Cloud;

/// <summary>
/// Odvodí stav OneDrive z atribútov súboru. ZJEDNODUŠENÉ: "Syncing" a chyby z atribútov odvodiť nejde,
/// treba Cloud Files API (spike S6). Mapovanie overiť na skutočnom OneDrive.
/// </summary>
public static class CloudStateMapper
{
    public const int RecallOnOpen = 0x00040000;        // FILE_ATTRIBUTE_RECALL_ON_OPEN
    public const int Pinned = 0x00080000;              // FILE_ATTRIBUTE_PINNED
    public const int Unpinned = 0x00100000;            // FILE_ATTRIBUTE_UNPINNED
    public const int RecallOnDataAccess = 0x00400000;  // FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS

    public const int ReparsePoint = 0x00000400;         // FILE_ATTRIBUTE_REPARSE_POINT (zástupný súbor cloudu)

    /// <summary>
    /// Stav položky v synchronizovanom priečinku (OneDrive…): ako ikonky v Prieskumníkovi.
    /// <paramref name="inSync"/>: z Cloud Files API (CfGetPlaceholderInfo); null = nezistené.
    /// Mimo synchronizovaného priečinka vráti <see cref="FromAttributes"/> (žiadna ikonka pre bežné súbory).
    /// </summary>
    public static CloudState From(int attributes, bool inSyncRoot, bool? inSync)
    {
        if (!inSyncRoot) return FromAttributes(attributes);
        if (inSync == false) return CloudState.Syncing;
        var state = FromAttributes(attributes);
        if (state != CloudState.None) return state;
        // Stiahnutý zástupný súbor bez pripnutia: „Dostupné v zariadení" (zelená fajka v obryse).
        return (attributes & ReparsePoint) != 0 ? CloudState.AvailableLocally : CloudState.None;
    }

    public static CloudState FromAttributes(int attributes)
    {
        if ((attributes & (RecallOnDataAccess | RecallOnOpen)) != 0) return CloudState.OnlineOnly;
        if ((attributes & Pinned) != 0) return CloudState.AlwaysKeep;
        if ((attributes & Unpinned) != 0) return CloudState.AvailableLocally;
        return CloudState.None;
    }
}
