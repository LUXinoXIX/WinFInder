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
        ("System.Image.Dimensions", "Rozmery"),
        ("System.Photo.DateTaken", "Odfotené"),
        ("System.Photo.CameraManufacturer", "Výrobca"),
        ("System.Photo.CameraModel", "Fotoaparát"),
        ("System.Photo.FocalLength", "Ohnisková vzdialenosť"),
        ("System.Photo.FNumber", "Clona"),
        ("System.Photo.ExposureTime", "Expozícia"),
        ("System.Photo.ISOSpeed", "ISO"),
        ("System.Media.Duration", "Dĺžka"),
        ("System.Video.FrameWidth", "Šírka videa"),
        ("System.Video.FrameHeight", "Výška videa"),
        ("System.Video.FrameRate", "Snímky za sekundu"),
        ("System.Music.Artist", "Interpret"),
        ("System.Music.AlbumTitle", "Album"),
        ("System.Audio.EncodingBitrate", "Dátový tok"),
        ("System.Title", "Názov"),
        ("System.Author", "Autor"),
        ("System.Document.PageCount", "Strany"),
        ("System.Document.WordCount", "Slová"),
        ("System.Media.Year", "Rok"),
    };

    private const int GpsFastPropertiesOnly = 0x8;
    private const int PdffDefault = 0;
    private static readonly Guid IidPropertyStore = new("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");

    public static Task<IReadOnlyList<(string Label, string Value)>> GetAsync(string path, CancellationToken cancellationToken = default) =>
        ShellThread.Default.RunAsync<IReadOnlyList<(string, string)>>(() => Read(path), cancellationToken);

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
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException)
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
