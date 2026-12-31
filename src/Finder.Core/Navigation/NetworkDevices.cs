namespace Finder.Core.Navigation;

/// <summary>Druh zariadenia v Sieti (ikona ako v Prieskumníkovi / Finderi namiesto žltého priečinka).</summary>
public enum NetworkDevice
{
    Computer,
    Mac,
    Server,
    Printer,
    Media,
    Phone,
    /// <summary>Distribúcia WSL v mieste Linux (nezisťuje sa podľa názvu).</summary>
    Linux,
}

/// <summary>
/// Odhad druhu zariadenia podľa názvu (Windows k počítačom v sieti druh neposiela): „MacBook-Pro", „Mac" (Parallels) → Mac,
/// „NAS", „Synology", „DiskStation", „srv" → server/NAS, tlačiarne podľa výrobcu, inak počítač.
/// </summary>
public static class NetworkDevices
{
    private static readonly string[] MacWords = { "mac", "macbook", "imac", "macmini", "mac-mini", "macpro", "mbp", "apple" };
    private static readonly string[] ServerWords = { "nas", "synology", "diskstation", "ds2", "ds9", "qnap", "truenas", "freenas", "unraid", "server", "srv", "fileserver", "storage", "wd-mycloud", "mycloud" };
    private static readonly string[] PrinterWords = { "printer", "print", "tlaciaren", "hp", "epson", "canon", "brother", "xerox", "kyocera", "ricoh", "lexmark", "konica" };
    private static readonly string[] MediaWords = { "tv", "media", "dlna", "plex", "kodi", "sonos", "chromecast", "roku" };
    private static readonly string[] PhoneWords = { "iphone", "ipad", "android", "galaxy", "pixel" };

    public static NetworkDevice Classify(string name)
    {
        var tokens = Tokens(name);
        if (Any(tokens, PhoneWords)) return NetworkDevice.Phone;
        if (Any(tokens, MacWords)) return NetworkDevice.Mac;
        if (Any(tokens, ServerWords) || tokens.Any(t => t.StartsWith("nas") || t.EndsWith("nas") || t.StartsWith("srv"))) return NetworkDevice.Server;
        if (Any(tokens, PrinterWords)) return NetworkDevice.Printer;
        if (Any(tokens, MediaWords)) return NetworkDevice.Media;
        return NetworkDevice.Computer;
    }

    private static string[] Tokens(string name) =>
        name.TrimStart('\\').ToLowerInvariant().Split(new[] { '-', '_', '.', ' ', '\'', '(', ')', '\\' }, StringSplitOptions.RemoveEmptyEntries);

    private static bool Any(string[] tokens, string[] words) => tokens.Any(t => words.Contains(t));
}
