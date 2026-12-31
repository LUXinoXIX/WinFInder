using System.Runtime.InteropServices;

namespace Finder.Shell;

/// <summary>
/// Údaje súboru pre náhľadový panel a okno Informácie (ako „Viac informácií" vo Finderi): fotka (dátum, fotoaparát, clona…),
/// video a zvuk (dĺžka, interpret…), dokument (strany, autor). Cez systém vlastností Shellu, texty formátuje Windows
/// v jazyku systému. Len rýchle vlastnosti (GPS_FASTPROPERTIESONLY): súbor sa kvôli tomu neotvára ani nesťahuje z OneDrive.
/// </summary>
public static class ShellProperties
{
    /// <summary>Kanonický názov vlastnosti → slovenský popis. Poradie = poradie v paneli.</summary>
    private static readonly (string Name, string Label)[] Wanted =
    {
        ("System.Image.Dimensions", T("Rozmery")),
        ("System.Photo.DateTaken", T("Odfotené")),
        ("System.Photo.CameraManufacturer", T("Výrobca")),
        ("System.Photo.CameraModel", T("Fotoaparát")),
        ("System.Photo.FocalLength", T("Ohnisková vzdialenosť")),
        ("System.Photo.FNumber", T("Clona")),
        ("System.Photo.ExposureTime", T("Expozícia")),
        ("System.Photo.ISOSpeed", "ISO"),
        ("System.Media.Duration", T("Dĺžka")),
        ("System.Video.FrameWidth", T("Šírka videa")),
        ("System.Video.FrameHeight", T("Výška videa")),
        ("System.Video.FrameRate", T("Snímky za sekundu")),
        ("System.Music.Artist", T("Interpret")),
        ("System.Music.AlbumTitle", T("Album")),
        ("System.Audio.EncodingBitrate", T("Dátový tok")),
        ("System.Title", T("Názov")),
        ("System.Author", T("Autor")),
        ("System.Document.PageCount", T("Strany")),
        ("System.Presentation.SlideCount", T("Snímky")),
        ("System.Document.WordCount", T("Slová")),
        // Staré dokumenty Office (.doc, .xls, .ppt) a iné formáty s vlastnosťami dokumentu; docx/xlsx/pptx číta DocumentDetails.
        ("System.Subject", T("Predmet")),
        ("System.Document.LastAuthor", T("Naposledy uložil")),
        ("System.Document.TotalEditingTime", T("Čas úprav")),
        ("System.Document.RevisionNumber", T("Revízia")),
        ("System.Company", T("Firma")),
        ("System.Keywords", T("Kľúčové slová")),
        ("System.Comment", T("Komentáre")),
        ("System.Media.Year", T("Rok")),
    };

    private const int GpsFastPropertiesOnly = 0x8;
    private const int PdffDefault = 0;
    private static readonly Guid IidPropertyStore = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");

    public static Task<IReadOnlyList<(string Label, string Value)>> GetAsync(string path, CancellationToken cancellationToken = default) =>
        ShellThread.Default.RunAsync<IReadOnlyList<(string, string)>>(() => Read(path), cancellationToken);

    /// <summary>Dátum odfotenia (miestny čas), alebo null. Tiež len rýchla vlastnosť: z OneDrive sa nič nesťahuje.</summary>
    public static Task<DateTime?> PhotoDateAsync(string path, CancellationToken cancellationToken = default) =>
        ShellThread.Default.RunAsync<DateTime?>(() =>
        {
            IPropertyStore? store = null;
            try
            {
                var iid = IidPropertyStore;
                if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, GpsFastPropertiesOnly, ref iid, out store) != 0 || store is null
                    || PSGetPropertyKeyFromName("System.Photo.DateTaken", out var key) != 0 || store.GetValue(ref key, out var value) != 0) return null;
                try
                {
                    return value.vt == 64 /* VT_FILETIME */ && value.p1.ToInt64() > 0 ? DateTime.FromFileTime(value.p1.ToInt64()) : null;
                }
                finally
                {
                    PropVariantClear(ref value);
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or NotImplementedException)
            {
                return null;
            }
            finally
            {
                if (store is not null) Marshal.ReleaseComObject(store);
            }
        }, cancellationToken);

    private static IReadOnlyList<(string, string)> Read(string path)
    {
        var result = new List<(string, string)>();
        IPropertyStore? store = null;
        try
        {
            var iid = IidPropertyStore;
            if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, GpsFastPropertiesOnly, ref iid, out store) != 0 || store is null)
                return result;
            foreach (var (name, label) in Wanted)
            {
                if (PSGetPropertyKeyFromName(name, out var key) != 0) continue;
                var value = new PropVariant();
                try
                {
                    if (store.GetValue(ref key, out value) != 0 || value.vt == 0) continue;
                    if (PSFormatForDisplayAlloc(ref key, ref value, PdffDefault, out var text) == 0 && !string.IsNullOrWhiteSpace(text))
                        result.Add((label, text.Trim('‎', '‏', ' ')));
                }
                finally
                {
                    PropVariantClear(ref value);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or NotImplementedException)
        {
        }
        finally
        {
            if (store is not null) Marshal.ReleaseComObject(store);
        }
        return result;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort vt;
        public ushort r1, r2, r3;
        public IntPtr p1;
        public IntPtr p2;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr bindContext, int flags, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);

    [DllImport("propsys.dll", CharSet = CharSet.Unicode)]
    private static extern int PSGetPropertyKeyFromName(string name, out PropertyKey key);

    [DllImport("propsys.dll", CharSet = CharSet.Unicode)]
    private static extern int PSFormatForDisplayAlloc(ref PropertyKey key, ref PropVariant value, int flags,
        [MarshalAs(UnmanagedType.LPWStr)] out string text);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);
}
