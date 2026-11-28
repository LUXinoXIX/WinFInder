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

    public static CloudState FromAttributes(int attributes)
    {
        if ((attributes & (RecallOnDataAccess | RecallOnOpen)) != 0) return CloudState.OnlineOnly;
        if ((attributes & Pinned) != 0) return CloudState.AlwaysKeep;
        if ((attributes & Unpinned) != 0) return CloudState.AvailableLocally;
        return CloudState.None;
    }
}
