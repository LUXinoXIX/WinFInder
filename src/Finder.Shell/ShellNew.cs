using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Finder.Shell;

/// <summary>Jedna položka ponuky „Nový ›" (rovnaké typy ako v Prieskumníkovi: Textový dokument, Word, Excel…).</summary>
public sealed record ShellNewItem(string Extension, string TypeName, ShellNewKind Kind, string? Template, byte[]? Data);

public enum ShellNewKind
{
    Empty,
    Template,
    Data,
}

/// <summary>
/// Ponuka „Nový ›" podľa registrov <c>ShellNew</c> (to isté, čo používa Prieskumník). Položky s príkazom alebo vlastným
/// handlerom (odkaz, kontakt…) sa vynechajú. Súbor sa vytvára cez IFileOperation.
/// </summary>
public static class ShellNew
{
    private static IReadOnlyList<ShellNewItem>? _cache;

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string source, StringBuilder output, int size, IntPtr reserved);

    /// <summary>Typy pre „Nový ›" (zoradené podľa názvu). Číta registre; výsledok sa pamätá.</summary>
    public static IReadOnlyList<ShellNewItem> GetItems()
    {
        if (_cache is not null) return _cache;
        var result = new List<ShellNewItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ext in CandidateExtensions())
        {
            if (!ext.StartsWith('.') || ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || !seen.Add(ext)) continue;
            try
            {
                if (Read(ext) is { } item) result.Add(item);
            }
            catch (Exception)
            {
                // Poškodený alebo neobvyklý záznam jednej prípony nesmie zhodiť celú ponuku.
            }
        }
        // Textový dokument ponúka Windows vždy; ak ho registre nemajú (iný editor), doplniť.
        if (!result.Any(i => i.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)))
            result.Add(new ShellNewItem(".txt", T("Textový dokument"), ShellNewKind.Empty, null, null));
        result.Sort((a, b) => string.Compare(a.TypeName, b.TypeName, StringComparison.CurrentCultureIgnoreCase));
        return _cache = result;
    }

    private static IEnumerable<string> CandidateExtensions()
    {
        // Zoznam, ktorý si pamätá Prieskumník, býva neúplný (napr. len .zip), preto vždy aj všetky prípony v HKCR.
        // Beží na pozadí (pri štarte), výsledok sa pamätá.
        var list = new List<string>();
        try
        {
            using var cache = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Discardable\PostSetup\ShellNew");
            if (cache?.GetValue("Classes") is string[] classes) list.AddRange(classes);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }
        list.AddRange(Registry.ClassesRoot.GetSubKeyNames().Where(n => n.StartsWith('.')));
        return list;
    }

    private static ShellNewItem? Read(string ext)
    {
        using var extKey = Registry.ClassesRoot.OpenSubKey(ext);
        if (extKey is null) return null;
        var progId = extKey.GetValue(null) as string;

        RegistryKey? shellNew = null;
        if (!string.IsNullOrEmpty(progId)) shellNew = extKey.OpenSubKey(progId + @"\ShellNew");
        shellNew ??= extKey.OpenSubKey("ShellNew");
        if (shellNew is null) return null;
        using (shellNew)
        {
            if (shellNew.GetValue("Command") is not null || shellNew.GetValue("Handler") is not null) return null;

            ShellNewKind kind;
            string? template = null;
            byte[]? data = null;
            if (shellNew.GetValue("FileName") is string fileName && fileName.Length > 0)
            {
                kind = ShellNewKind.Template;
                template = Environment.ExpandEnvironmentVariables(fileName);
            }
            else if (shellNew.GetValue("Data") is { } raw)
            {
                kind = ShellNewKind.Data;
                data = raw as byte[] ?? Encoding.Default.GetBytes(raw.ToString() ?? "");
            }
            else if (shellNew.GetValue("NullFile") is not null)
            {
                kind = ShellNewKind.Empty;
            }
            else
            {
                return null;
            }

            var name = shellNew.GetValue("ItemName") is string itemName ? Indirect(itemName) : null;
            name ??= ShellInfo.GetTypeName("x" + ext, isDirectory: false);
            if (string.IsNullOrWhiteSpace(name)) return null;
            return new ShellNewItem(ext, name, kind, template, data);
        }
    }

    private static string? Indirect(string value)
    {
        if (!value.StartsWith('@')) return value;
        var buffer = new StringBuilder(512);
        return SHLoadIndirectString(value, buffer, buffer.Capacity, IntPtr.Zero) == 0 ? buffer.ToString() : null;
    }

    /// <summary>„Nový textový dokument.txt", „Nový textový dokument (2).txt"…</summary>
    public static string NewName(string folder, ShellNewItem item)
    {
        var type = item.TypeName;
        if (type.Length > 1 && char.IsUpper(type[0]) && char.IsLower(type[1])) type = char.ToLower(type[0]) + type[1..];
        return UniqueName(folder, F("Nový {0}", type), item.Extension);
    }

    public static string UniqueName(string folder, string stem, string ext)
    {
        var candidate = stem + ext;
        for (var i = 2; Path.Exists(Path.Combine(folder, candidate)); i++) candidate = $"{stem} ({i}){ext}";
        return candidate;
    }

    /// <summary>Vytvorí nový súbor v priečinku (cez IFileOperation). Vráti jeho názov.</summary>
    public static async Task<string?> CreateAsync(IntPtr owner, string folder, ShellNewItem item)
    {
        var name = NewName(folder, item);
        switch (item.Kind)
        {
            case ShellNewKind.Template when item.Template is { } template && Path.IsPathRooted(template) && File.Exists(template):
                return await ShellOperations.CopyAsAsync(owner, template, folder, name) ? name : null;
            case ShellNewKind.Template when item.Template is { } template:
                // Šablóna podľa názvu (hľadá sa v %WINDIR%\ShellNew a v priečinkoch šablón).
                return await ShellOperations.NewFileAsync(owner, folder, name, Path.GetFileName(template)) ? name : null;
            case ShellNewKind.Data when item.Data is { } data:
                var temp = Path.Combine(Path.GetTempPath(), "FinderForWindows", Guid.NewGuid().ToString("N") + item.Extension);
                Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
                await File.WriteAllBytesAsync(temp, data);
                try
                {
                    return await ShellOperations.CopyAsAsync(owner, temp, folder, name) ? name : null;
                }
                finally
                {
                    File.Delete(temp);
                }
            default:
                return await ShellOperations.NewFileAsync(owner, folder, name, null) ? name : null;
        }
    }
}

/// <summary>Virtuálne miesta Windowsu (Ovládací panel, Kôš, Sieť…), zatiaľ sa otvoria v Prieskumníkovi.</summary>
public static class ShellPlaces
{
    public const string ControlPanel = "shell:::{26EE0668-A00A-44D7-9371-BEB064C98683}";
    public const string RecycleBin = "shell:RecycleBinFolder";
    public const string Network = "shell:NetworkPlacesFolder";
    public const string ThisPc = "shell:MyComputerFolder";
    public const string Settings = "ms-settings:";

    public static void Open(string location)
    {
        var info = location.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
            ? new ProcessStartInfo("explorer.exe", location)
            : new ProcessStartInfo(location) { UseShellExecute = true };
        Process.Start(info);
    }
}
