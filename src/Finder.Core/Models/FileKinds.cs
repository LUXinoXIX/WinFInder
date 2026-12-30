namespace Finder.Core.Models;

/// <summary>Druh položky ako vo Finderi (filter hľadania, zoskupenie podľa druhu).</summary>
public enum FileKind
{
    Folder,
    Image,
    Video,
    Audio,
    Pdf,
    Document,
    Spreadsheet,
    Presentation,
    Text,
    Archive,
    Application,
    Other,
}

public static class FileKinds
{
    private static readonly Dictionary<string, FileKind> ByExtension = Build();

    private static Dictionary<string, FileKind> Build()
    {
        var map = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
        void Add(FileKind kind, params string[] extensions)
        {
            foreach (var e in extensions) map[e] = kind;
        }
        Add(FileKind.Image, ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".ico", ".jfif", ".heic", ".heif", ".webp",
            ".svg", ".raw", ".cr2", ".nef", ".arw", ".dng", ".psd");
        Add(FileKind.Video, ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".3gp", ".mpg", ".mpeg", ".m2ts", ".mts");
        Add(FileKind.Audio, ".mp3", ".m4a", ".aac", ".wav", ".wma", ".flac", ".ogg", ".opus", ".aiff", ".aif");
        Add(FileKind.Pdf, ".pdf");
        Add(FileKind.Document, ".doc", ".docx", ".docm", ".dot", ".dotx", ".odt", ".rtf", ".pages", ".xps", ".epub");
        Add(FileKind.Spreadsheet, ".xls", ".xlsx", ".xlsm", ".xlsb", ".ods", ".csv", ".numbers");
        Add(FileKind.Presentation, ".ppt", ".pptx", ".pptm", ".odp", ".key");
        Add(FileKind.Text, ".txt", ".md", ".log", ".json", ".xml", ".yml", ".yaml", ".ini", ".cfg", ".config", ".html", ".htm",
            ".css", ".js", ".ts", ".cs", ".py", ".ps1", ".cmd", ".bat", ".sh", ".sql", ".c", ".cpp", ".h", ".java", ".toml");
        Add(FileKind.Archive, ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".tbz2", ".tbz", ".txz", ".tzst", ".bz2", ".xz", ".zst", ".iso", ".cab");
        Add(FileKind.Application, ".exe", ".msi", ".msix", ".appx", ".lnk", ".bat", ".cmd", ".com");
        // .bat / .cmd: skript je text (obsah sa dá hľadať), nie aplikácia
        map[".bat"] = FileKind.Text;
        map[".cmd"] = FileKind.Text;
        return map;
    }

    public static FileKind Of(FileSystemItem item) => item.IsDirectory ? FileKind.Folder : Of(item.Name);

    public static FileKind Of(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot > 0 && ByExtension.TryGetValue(name[dot..], out var kind) ? kind : FileKind.Other;
    }

    /// <summary>Slovenský názov druhu (množné číslo, pre filter a nadpisy skupín).</summary>
    public static string Title(FileKind kind) => kind switch
    {
        FileKind.Folder => T("Priečinky"),
        FileKind.Image => T("Obrázky"),
        FileKind.Video => T("Videá"),
        FileKind.Audio => T("Hudba a zvuk"),
        FileKind.Pdf => T("Dokumenty PDF"),
        FileKind.Document => T("Dokumenty"),
        FileKind.Spreadsheet => T("Tabuľky"),
        FileKind.Presentation => T("Prezentácie"),
        FileKind.Text => T("Text"),
        FileKind.Archive => T("Archívy"),
        FileKind.Application => T("Aplikácie"),
        _ => T("Ostatné"),
    };

    /// <summary>Slová pre filter v texte hľadania (druh:obrázok, kind:pdf…), bez diakritiky, malými písmenami.</summary>
    public static FileKind? FromWord(string word) => word switch
    {
        "priecinok" or "priecinky" or "folder" => FileKind.Folder,
        "obrazok" or "obrazky" or "foto" or "fotka" or "fotky" or "image" => FileKind.Image,
        "video" or "videa" or "film" or "movie" => FileKind.Video,
        "hudba" or "zvuk" or "audio" or "music" => FileKind.Audio,
        "pdf" => FileKind.Pdf,
        "dokument" or "dokumenty" or "word" or "document" => FileKind.Document,
        "tabulka" or "tabulky" or "excel" or "spreadsheet" => FileKind.Spreadsheet,
        "prezentacia" or "prezentacie" or "powerpoint" or "presentation" => FileKind.Presentation,
        "text" => FileKind.Text,
        "archiv" or "archivy" or "zip" or "archive" => FileKind.Archive,
        "aplikacia" or "aplikacie" or "program" or "app" => FileKind.Application,
        _ => null,
    };
}
