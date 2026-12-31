namespace Finder.Core.Tabs;

/// <summary>Plocha: pomenovaná skupina kariet (aj s dvoma panelmi), ktorú si používateľ uložil a otvorí jedným klikom.</summary>
public sealed record Workspace(string Name, WindowSession Window);

/// <summary>Zoznam uložených plôch. Názvy sú jedinečné bez ohľadu na veľkosť písmen.</summary>
public static class Workspaces
{
    public static Workspace? Find(IEnumerable<Workspace> all, string? name) =>
        name is null ? null : all.FirstOrDefault(w => Same(w.Name, name));

    /// <summary>Uloží plochu; rovnaký názov ju nahradí na jej mieste, nová ide na koniec.</summary>
    public static List<Workspace> Save(IEnumerable<Workspace> all, string name, WindowSession window)
    {
        var result = all.ToList();
        var saved = new Workspace(name.Trim(), window);
        var index = result.FindIndex(w => Same(w.Name, name));
        if (index >= 0) result[index] = saved;
        else result.Add(saved);
        return result;
    }

    /// <summary>Premenuje plochu. Null = nový názov už má iná plocha.</summary>
    public static List<Workspace>? Rename(IEnumerable<Workspace> all, string from, string to)
    {
        var result = all.ToList();
        var index = result.FindIndex(w => Same(w.Name, from));
        if (index < 0) return result;
        if (result.FindIndex(w => Same(w.Name, to)) is var taken && taken >= 0 && taken != index) return null;
        result[index] = result[index] with { Name = to.Trim() };
        return result;
    }

    public static List<Workspace> Remove(IEnumerable<Workspace> all, string name) => all.Where(w => !Same(w.Name, name)).ToList();

    public static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.CurrentCultureIgnoreCase);
}
