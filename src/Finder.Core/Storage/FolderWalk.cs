using Finder.Core.Cloud;

namespace Finder.Core.Storage;

/// <summary>Spoločné pravidlá pri prechádzaní stromu priečinkov (duplikáty, porovnanie, čo zaberá miesto).</summary>
internal static class FolderWalk
{
    private const int OnlineOnlyMask = CloudStateMapper.RecallOnDataAccess | CloudStateMapper.RecallOnOpen | (int)FileAttributes.Offline;

    internal static readonly EnumerationOptions Options = new() { AttributesToSkip = 0, IgnoreInaccessible = false, ReturnSpecialDirectories = false };

    /// <summary>Súbor je len v cloude: čítanie obsahu by ho stiahlo.</summary>
    internal static bool IsOnlineOnly(FileSystemInfo info) => ((int)info.Attributes & OnlineOnlyMask) != 0;

    /// <summary>Junction alebo symlink. Priečinok OneDrive je tiež reparse point, ale nikam neodkazuje, preto sa prejde.</summary>
    internal static bool IsLink(FileSystemInfo info)
    {
        if (!info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        try
        {
            return info.LinkTarget is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    internal static bool IsAccessProblem(Exception ex) => ex is UnauthorizedAccessException or IOException or System.Security.SecurityException;
}
