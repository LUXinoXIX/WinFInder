using System.Runtime.InteropServices;

namespace Finder.Shell;

/// <summary>
/// Hľadanie v obsahu cez index Windows (Windows Search, rovnako ako Prieskumník): Word, Excel, PDF, e-maily…
/// Cez ADO a poskytovateľa Search.CollatorDSO (súčasť Windows, bez ďalších balíkov). Index sa len číta,
/// súbory sa neotvárajú (OneDrive nič nesťahuje). Priečinky mimo indexu (napr. sieťové) nevrátia nič.
/// </summary>
public static class WindowsSearchIndex
{
    /// <summary>Cesta je v predvolenom rozsahu indexu (používateľský priečinok na lokálnom disku).</summary>
    public static bool IsLikelyIndexed(string folder)
    {
        if (folder.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\');
        var path = folder.TrimEnd('\\');
        return path.Equals(home, StringComparison.OrdinalIgnoreCase) || path.StartsWith(home + "\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Cesty položiek pod <paramref name="scope"/>, ktorých obsah alebo názov obsahuje všetky slová.
    /// Null = index nie je dostupný (služba vypnutá, chyba).
    /// </summary>
    public static Task<IReadOnlyList<string>?> QueryAsync(string scope, IReadOnlyList<string> words, int maxResults, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<string>?>(() =>
        {
            if (words.Count == 0) return Array.Empty<string>();
            var type = Type.GetTypeFromProgID("ADODB.Connection");
            if (type is null) return null;
            dynamic? connection = null;
            dynamic? records = null;
            try
            {
                connection = Activator.CreateInstance(type)!;
                connection.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
                records = connection.Execute(BuildSql(scope, words, maxResults));
                var paths = new List<string>();
                while (!(bool)records.EOF)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (records.Fields.Item(0).Value is string path) paths.Add(path);
                    records.MoveNext();
                }
                return paths;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException
                                           or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                return null;
            }
            finally
            {
                try
                {
                    records?.Close();
                    connection?.Close();
                }
                catch (COMException)
                {
                }
            }
        }, cancellationToken);

    internal static string BuildSql(string scope, IReadOnlyList<string> words, int maxResults)
    {
        var url = "file:" + scope.TrimEnd('\\').Replace('\\', '/');
        var conditions = words.Select(w =>
        {
            var clean = new string(w.Where(c => c is not '"' and not '\'' and not '*' and not '%' and not '[' and not ']').ToArray());
            return $"(CONTAINS(*, '\"{clean}*\"') OR System.FileName LIKE '%{clean}%')";
        });
        return $"SELECT TOP {maxResults} System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='{url.Replace("'", "''")}' AND "
               + string.Join(" AND ", conditions);
    }
}
