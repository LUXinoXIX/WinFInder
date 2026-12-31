using System.Security.Cryptography;

namespace Finder.Core.Storage;

/// <summary>Kontrolný súčet SHA-256 celého súboru a porovnanie s tým, ktorý uvádza výrobca.</summary>
public static class FileChecksum
{
    /// <param name="progress">Podiel 0 až 1.</param>
    public static async Task<string> Sha256Async(string path, IProgress<double>? progress = null, CancellationToken token = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan | FileOptions.Asynchronous);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1024 * 1024];
        long done = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            done += read;
            progress?.Report(stream.Length == 0 ? 1 : (double)done / stream.Length);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Zhoda s vloženým textom: medzery a veľkosť písmen nevadia, text môže obsahovať aj názov súboru („abc…  subor.iso").</summary>
    public static bool Matches(string checksum, string pasted) =>
        new string(pasted.Where(c => !char.IsWhiteSpace(c)).ToArray()).Contains(checksum, StringComparison.OrdinalIgnoreCase);
}
