using System.IO;
using Finder.Core.Cloud;
using Finder.Core.Documents;
using Finder.Core.Models;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// „Viac informácií" o súbore pre náhľadový panel a okno Informácie. Dokumenty Office (docx, xlsx, pptx…) číta priamo
/// zo súboru (autor, naposledy uložil, kedy uložené, strany, snímky, hárky…), funguje aj bez nainštalovaného Office.
/// Ostatné súbory (fotky, video, hudba, PDF, staré .doc/.xls/.ppt) cez vlastnosti Shellu.
/// Súbor „iba online" sa neotvára (nič sa nesťahuje z OneDrive).
/// </summary>
internal static class DocumentDetails
{
    public static async Task<IReadOnlyList<(string Label, string Value)>> GetAsync(FileSystemItem item, bool full, CancellationToken token)
    {
        if (item.IsDirectory || item.Cloud == CloudState.OnlineOnly) return Array.Empty<(string, string)>();
        if (OfficeDocument.IsSupported(item.FullPath))
        {
            var info = await Task.Run(() => IsLocal(item.FullPath) ? OfficeDocument.Read(item.FullPath) : null, token);
            if (info is not null) return OfficeRows(info, full);
        }
        var properties = await ShellProperties.GetAsync(item.FullPath, token);
        return MergeVideoSize(properties).ToList();
    }

    /// <summary>Znovu over atribúty tesne pred otvorením: zástupný súbor OneDrive by sa pri čítaní stiahol.</summary>
    private static bool IsLocal(string path)
    {
        try
        {
            var attributes = (int)File.GetAttributes(path);
            return (attributes & (CloudStateMapper.RecallOnDataAccess | CloudStateMapper.RecallOnOpen | (int)FileAttributes.Offline)) == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Riadky pre dokument Office. Náhľad ukazuje to podstatné, okno Informácie všetko.</summary>
    internal static List<(string Label, string Value)> OfficeRows(OfficeDocumentInfo info, bool full)
    {
        var rows = new List<(string, string)>();
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) rows.Add((label, value));
        }
        string? Number(int? n) => n?.ToString("N0", Loc.Culture);

        if (full) Add(T("Názov"), info.Title);
        if (full) Add(T("Predmet"), info.Subject);
        Add(T("Autor"), info.Author);
        if (info.LastModifiedBy != info.Author || full) Add(T("Naposledy uložil"), info.LastModifiedBy);
        if (info.LastSaved is { } saved) Add(T("Naposledy uložené"), MainWindow.FormatDateTime(saved));
        if (full && info.ContentCreated is { } created) Add(T("Obsah vytvorený"), MainWindow.FormatDateTime(created));
        Add(T("Strany"), Number(info.Pages));
        Add(T("Snímky"), Number(info.Slides));
        if (full) Add(T("Skryté snímky"), Number(info.HiddenSlides));
        if (full) Add(T("Poznámky"), Number(info.Notes));
        if (info.Sheets.Count > 0) Add(T("Hárky"), SheetText(info.Sheets));
        Add(T("Slová"), Number(info.Words));
        if (full) Add(T("Znaky (s medzerami)"), Number(info.Characters));
        if (full) Add(T("Riadky"), Number(info.Lines));
        if (full) Add(T("Odseky"), Number(info.Paragraphs));
        if (info.EditingMinutes is { } minutes) Add(T("Čas úprav"), FormatMinutes(minutes));
        if (full) Add(T("Revízia"), Number(info.Revision));
        if (full) Add(T("Firma"), info.Company);
        if (full) Add(T("Kľúčové slová"), info.Keywords);
        if (full) Add(T("Kategória"), info.Category);
        if (full) Add(T("Komentáre"), info.Comments);
        if (full) Add(T("Šablóna"), info.Template);
        if (full && info.LastPrinted is { } printed) Add(T("Naposledy vytlačené"), MainWindow.FormatDateTime(printed));
        if (full) Add(T("Aplikácia"), info.Application);
        return rows;
    }

    internal static string FormatMinutes(int minutes) =>
        minutes < 60 ? F("{0} min", minutes) : F("{0} h {1} min", minutes / 60, minutes % 60);

    private static string SheetText(IReadOnlyList<string> sheets)
    {
        const int Shown = 4;
        var names = string.Join(", ", sheets.Take(Shown)) + (sheets.Count > Shown ? ", …" : "");
        return F("{0}: {1}", Plural(sheets.Count, "{0} hárok", "{0} hárky", "{0} hárkov"), names);
    }

    /// <summary>Šírka a výška videa spolu ako „Rozlíšenie"; ostatné ako sú.</summary>
    internal static IEnumerable<(string Label, string Value)> MergeVideoSize(IReadOnlyList<(string Label, string Value)> properties)
    {
        string widthLabel = T("Šírka videa"), heightLabel = T("Výška videa");
        var width = properties.FirstOrDefault(p => p.Label == widthLabel).Value;
        var height = properties.FirstOrDefault(p => p.Label == heightLabel).Value;
        foreach (var p in properties)
        {
            if (p.Label == widthLabel)
            {
                if (height is not null) yield return (T("Rozlíšenie"), F("{0} × {1}", Digits(width), Digits(height)));
                continue;
            }
            if (p.Label == heightLabel) continue;
            yield return p;
        }

        static string Digits(string? text) => new((text ?? "").Where(char.IsDigit).ToArray());
    }
}
