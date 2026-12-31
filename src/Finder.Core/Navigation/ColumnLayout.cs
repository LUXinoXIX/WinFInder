namespace Finder.Core.Navigation;

/// <summary>Rozloženie stĺpcov v ploche: posledný vyplní miesto, ktoré vpravo zostalo, aby tam nebol prázdny pás.</summary>
public static class ColumnLayout
{
    /// <summary>
    /// Šírka posledného stĺpca, ktorou siahne po pravý okraj plochy. 0 = netreba rozťahovať (stĺpce plochu vyplnia
    /// alebo sa posúvajú). Počíta sa v celých bodoch obrazovky ako vo WPF, aby zaokrúhlenie nevyvolalo posuvník.
    /// </summary>
    /// <param name="viewport">Šírka plochy pre stĺpce.</param>
    /// <param name="widths">Šírky stĺpcov nastavené používateľom.</param>
    /// <param name="scale">Mierka obrazovky (1,25 = 125 %).</param>
    public static double LastColumnFill(double viewport, IReadOnlyList<double> widths, double scale = 1)
    {
        if (widths.Count == 0) return 0;
        var left = Math.Floor(viewport * scale + 0.001);
        for (var i = 0; i < widths.Count - 1; i++) left -= Math.Round(widths[i] * scale);
        return left > Math.Round(widths[^1] * scale) ? left / scale : 0;
    }
}
