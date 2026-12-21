using System.Security.Cryptography;

namespace Finder.Core.Updates;

/// <summary>
/// Zistí a stiahne novú verziu z verejného GitHub Release (pevná značka <c>latest-build</c>, priame adresy
/// <c>…/releases/download/latest-build/&lt;súbor&gt;</c> bez limitu GitHub API). O používateľovi sa nič neposiela.
/// Inštalátor sa uloží len ak sedí SHA-256 z <c>latest.json</c>.
/// </summary>
public sealed class UpdateClient(HttpClient http, string feed)
{
    public const string ManifestName = "latest.json";

    /// <summary>Prefix inštalátorov v priečinku aktualizácií (staré verzie sa pri stiahnutí novej zmažú).</summary>
    public const string SetupPrefix = "FinderForWindows-Setup";

    private readonly string _feed = feed.TrimEnd('/');

    /// <summary>Stránka vydania pre ručné stiahnutie (…/releases/tag/latest-build).</summary>
    public static string ReleasePage(string feed) => feed.TrimEnd('/').Replace("/releases/download/", "/releases/tag/", StringComparison.Ordinal);

    /// <summary>Najnovšie vydanie, alebo null, keď <c>latest.json</c> chýba alebo je neplatný.</summary>
    public async Task<UpdateManifest?> GetLatestAsync(CancellationToken cancellation = default)
    {
        using var response = await http.GetAsync($"{_feed}/{ManifestName}", cancellation).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        var json = await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
        return UpdateManifest.Parse(json);
    }

    /// <summary>Novšia verzia ako <paramref name="currentVersion"/>, inak null.</summary>
    public async Task<UpdateManifest?> CheckAsync(string currentVersion, CancellationToken cancellation = default)
    {
        var latest = await GetLatestAsync(cancellation).ConfigureAwait(false);
        return latest is not null && UpdateVersion.IsNewer(latest.Version, currentVersion) ? latest : null;
    }

    /// <summary>
    /// Stiahne inštalátor do <paramref name="folder"/> a overí SHA-256. Ak tam už je so správnym hashom, nesťahuje sa znova.
    /// Staršie inštalátory v priečinku sa zmažú. Zlý hash = <see cref="InvalidDataException"/> (súbor sa zmaže).
    /// </summary>
    public async Task<string> DownloadAsync(UpdateManifest manifest, string folder, IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        if (!UpdateManifest.IsSafeFileName(manifest.File)) throw new InvalidDataException("Neplatný názov súboru aktualizácie.");
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, manifest.File);
        if (File.Exists(target) && await HashAsync(target, cancellation).ConfigureAwait(false) == manifest.Sha256)
        {
            DeleteOthers(folder, manifest.File);
            return target;
        }

        var part = target + ".part";
        try
        {
            using (var response = await http.GetAsync($"{_feed}/{manifest.File}", HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? manifest.Size;
                await using var source = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
                await using var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellation).ConfigureAwait(false);
                    done += read;
                    if (total is > 0) progress?.Report(Math.Min(1.0, (double)done / total.Value));
                }
            }
            if (await HashAsync(part, cancellation).ConfigureAwait(false) != manifest.Sha256)
                throw new InvalidDataException("Stiahnutý inštalátor nemá očakávaný SHA-256.");
            File.Move(part, target, overwrite: true);
            DeleteOthers(folder, manifest.File);
            return target;
        }
        finally
        {
            TryDelete(part);
        }
    }

    public static async Task<string> HashAsync(string path, CancellationToken cancellation = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation).ConfigureAwait(false));
    }

    private static void DeleteOthers(string folder, string keep)
    {
        foreach (var file in Directory.EnumerateFiles(folder, SetupPrefix + "*"))
            if (!string.Equals(Path.GetFileName(file), keep, StringComparison.OrdinalIgnoreCase)) TryDelete(file);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>Parametre tichej inštalácie aktualizácie (Inno Setup). <c>/UPDATE=1</c> = nemeniť voľbu Finder namiesto Prieskumníka a po inštalácii spustiť Finder.</summary>
public static class UpdateInstaller
{
    public const string Arguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /UPDATE=1";

    /// <summary>Nainštalované cez Inno Setup (vedľa programu je odinštalátor)? Inak je to prenosný .exe a ponúkne sa len stiahnutie.</summary>
    public static bool IsInstalled(string? exePath, Func<string, bool> fileExists) =>
        exePath is not null && Path.GetDirectoryName(exePath) is { } dir && fileExists(Path.Combine(dir, "unins000.exe"));
}
