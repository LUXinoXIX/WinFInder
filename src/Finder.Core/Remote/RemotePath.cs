using System.Diagnostics.CodeAnalysis;
using Finder.Core.Navigation;

namespace Finder.Core.Remote;

public enum RemoteProtocol
{
    /// <summary>Prenos cez SSH (port 22). Šifrované.</summary>
    Sftp,
    /// <summary>FTP cez TLS (port 21, na porte 990 šifrované hneď od začiatku).</summary>
    Ftps,
    /// <summary>Obyčajné FTP (port 21). Heslo aj súbory idú po sieti nešifrované.</summary>
    Ftp,
    /// <summary>WebDAV cez HTTPS (port 443): Nextcloud, ownCloud, NAS. Šifrované.</summary>
    Davs,
    /// <summary>WebDAV cez HTTP (port 80). Heslo aj súbory idú po sieti nešifrované.</summary>
    Dav,
}

/// <summary>Server a používateľ. <see cref="Key"/> je zároveň koreň cesty (<c>sftp:\meno@server</c>).</summary>
public sealed record RemoteAddress(RemoteProtocol Protocol, string Host, int Port, string User)
{
    public static int DefaultPort(RemoteProtocol protocol) => protocol switch
    {
        RemoteProtocol.Sftp => 22,
        RemoteProtocol.Davs => 443,
        RemoteProtocol.Dav => 80,
        _ => 21,
    };

    /// <summary>Heslo a súbory idú po sieti čitateľne.</summary>
    public bool IsUnencrypted => Protocol is RemoteProtocol.Ftp or RemoteProtocol.Dav;

    public string Scheme => Protocol.ToString().ToLowerInvariant();

    private string Authority =>
        (User.Length > 0 ? Uri.EscapeDataString(User).Replace("%40", "@") + "@" : "")
        + (Host.Contains(':') ? $"[{Host}]" : Host)
        + (Port == DefaultPort(Protocol) ? "" : ":" + Port.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Koreň servera v tvare, v akom s ním pracuje Finder: <c>sftp:\meno@server:2222</c>.</summary>
    public string Key => Scheme + ":\\" + Authority;

    /// <summary>Adresa ako v prehliadači: <c>sftp://meno@server:2222</c>.</summary>
    public string Url => Scheme + "://" + Authority;
}

/// <summary>
/// Cesty na serveroch SFTP / FTPS / FTP. Vnútri Findra majú tvar <c>sftp:\meno@server\priečinok\súbor</c>: rovnaký oddeľovač
/// ako ostatné cesty a len jedno „\" za protokolom, takže ho Path.GetDirectoryName ani Path.Combine nepokazia.
/// Používateľ píše a vidí <c>sftp://meno@server/priečinok</c>.
/// </summary>
public static class RemotePath
{
    /// <summary>Znak „\" v názve súboru na serveri (v Linuxe povolený) – náhradný znak ako vo WSL.</summary>
    private const char BackslashStandIn = '\uF05C';

    public static bool IsRemote([NotNullWhen(true)] string? path) => path is not null && SchemeOf(path) is not null;

    private static (RemoteProtocol Protocol, int Length)? SchemeOf(string path)
    {
        foreach (var protocol in Enum.GetValues<RemoteProtocol>())
        {
            var scheme = protocol.ToString();
            if (path.Length > scheme.Length + 1 && path[scheme.Length] == ':' && path[scheme.Length + 1] is '\\' or '/'
                && path.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) return (protocol, scheme.Length + 1);
        }
        return null;
    }

    /// <summary>Rozloží cestu Findra alebo adresu s „/" na server a cestu na serveri (<c>/priečinok/súbor</c>). Null = nie je to platná adresa.</summary>
    public static (RemoteAddress Address, string ServerPath)? Parse(string? path)
    {
        if (path is null || SchemeOf(path) is not { } scheme) return null;
        var parts = path[scheme.Length..].Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;

        var authority = parts[0];
        var at = authority.LastIndexOf('@');
        var user = at < 0 ? "" : authority[..at];
        var host = authority[(at + 1)..];
        // Adresa skopírovaná aj s heslom (sftp://meno:heslo@server): heslo sa do cesty nesmie dostať.
        if (user.IndexOf(':') is >= 0 and var colon) user = user[..colon];
        try
        {
            user = Uri.UnescapeDataString(user);
        }
        catch (UriFormatException)
        {
        }

        if (user.Any(char.IsControl)) return null;   // nový riadok v mene by FTP server vykonal ako ďalší príkaz

        var port = RemoteAddress.DefaultPort(scheme.Protocol);
        var portText = "";
        if (host.StartsWith('['))
        {
            var end = host.IndexOf(']');
            if (end < 0) return null;
            portText = host[(end + 1)..].TrimStart(':');
            host = host[1..end];
        }
        else if (host.Count(c => c == ':') == 1)
        {
            var split = host.IndexOf(':');
            portText = host[(split + 1)..];
            host = host[..split];
        }
        if (portText.Length > 0 && (!int.TryParse(portText, out port) || port is < 1 or > 65535)) return null;
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown) return null;

        var address = new RemoteAddress(scheme.Protocol, host.ToLowerInvariant(), port, user);
        return (address, "/" + string.Join('/', parts.Skip(1).Select(p => p.Replace(BackslashStandIn, '\\'))));
    }

    /// <summary>Webová adresa WebDAV (tak ju ukazuje Nextcloud) ako adresa Findra: <c>https://…</c> → <c>davs://…</c>. Iné nezmenené.</summary>
    public static string FromWebAddress(string text)
    {
        var (web, scheme) = text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? ("https://", "davs://")
            : text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? ("http://", "dav://") : ("", "");
        if (web.Length == 0) return text;
        var rest = text[web.Length..].Split('?', '#')[0];
        var slash = rest.IndexOf('/');
        // V ceste sú medzery a diakritika zakódované (%20); meno pred serverom rozkóduje Parse.
        return scheme + (slash < 0 ? rest : rest[..slash] + Uri.UnescapeDataString(rest[slash..]));
    }

    /// <summary>Cesta Findra zo servera a cesty na ňom.</summary>
    public static string From(RemoteAddress address, string serverPath)
    {
        var result = address.Key;
        foreach (var part in serverPath.Split('/', StringSplitOptions.RemoveEmptyEntries)) result = Combine(result, part);
        return result;
    }

    /// <summary>Položka v priečinku; <paramref name="name"/> je názov tak, ako ho pozná server.</summary>
    public static string Combine(string folder, string name) => folder.TrimEnd('\\') + "\\" + name.Replace('\\', BackslashStandIn);

    /// <summary>Jednotný zápis (<c>sftp://Server:22/a/</c> → <c>sftp:\server\a</c>); iné cesty a neplatné adresy nezmenené.</summary>
    public static string Normalize(string path) => Parse(path) is { } p ? From(p.Address, p.ServerPath) : path;

    /// <summary>Adresa pre používateľa a na kopírovanie: <c>sftp://meno@server/priečinok</c>; iné cesty nezmenené.</summary>
    public static string Display(string path) => Parse(path) is { } p ? p.Address.Url + p.ServerPath : path;

    public static string? Parent(string path)
    {
        if (Parse(path) is not { } p || p.ServerPath == "/") return null;
        return From(p.Address, p.ServerPath[..p.ServerPath.LastIndexOf('/')]);
    }

    /// <summary>Koreň servera (<c>sftp:\meno@server</c>), na porovnanie, či sú dve cesty na tom istom serveri.</summary>
    public static string? Root(string path) => Parse(path)?.Address.Key;

    internal static IReadOnlyList<PathSegment> Segments(string path)
    {
        if (Parse(path) is not { } p) throw new ArgumentException(T("Neplatná adresa servera."), nameof(path));
        var current = p.Address.Key;
        var result = new List<PathSegment> { new(p.Address.Host, current) };
        foreach (var part in p.ServerPath.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Combine(current, part);
            result.Add(new PathSegment(part, current));
        }
        return result;
    }

    /// <summary>
    /// Názov zo servera ako názov súboru vo Windowse. Server môže poslať čokoľvek („..", „a:b", „CON"): znaky, ktoré Windows
    /// nedovolí alebo ktoré by zapísali mimo cieľového priečinka, sa nahradia „_".
    /// </summary>
    public static string LocalName(string name)
    {
        var chars = name.Select(c => c < ' ' || c is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' or BackslashStandIn ? '_' : c).ToArray();
        var text = new string(chars);
        var trimmed = text.TrimEnd('.', ' ');
        if (trimmed.Length < text.Length) text = trimmed + new string('_', text.Length - trimmed.Length);   // Windows bodky a medzery na konci zahodí
        if (text.Length == 0) return "_";
        var stem = text.Split('.')[0].TrimEnd().ToUpperInvariant();
        var reserved = stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
                       || stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                                           && (char.IsAsciiDigit(stem[3]) || stem[3] is '¹' or '²' or '³');
        return reserved ? "_" + text : text;
    }
}
