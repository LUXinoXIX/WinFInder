using System.Text.Json;
using Finder.Core.Tabs;

namespace Finder.Core.Tests;

public sealed class WorkspacesTests
{
    private static WindowSession Tabs(params string[] paths) => new(paths.Select(p => new TabSession(p)).ToList());

    [Fact]
    public void Same_name_replaces_in_place()
    {
        var all = Workspaces.Save(Workspaces.Save([], "Účty", Tabs(@"C:\a")), "Fotky", Tabs(@"C:\b"));
        all = Workspaces.Save(all, " účty ", Tabs(@"C:\c", @"C:\d"));
        Assert.Equal(new[] { "účty", "Fotky" }, all.Select(w => w.Name));
        Assert.Equal(2, all[0].Window.Tabs.Count);
    }

    [Fact]
    public void Rename_refuses_a_taken_name_but_allows_changing_case()
    {
        var all = Workspaces.Save(Workspaces.Save([], "Účty", Tabs(@"C:\a")), "Fotky", Tabs(@"C:\b"));
        Assert.Null(Workspaces.Rename(all, "Účty", "fotky"));
        Assert.Equal("ÚČTY", Workspaces.Rename(all, "Účty", "ÚČTY")![0].Name);
        Assert.Equal("Fotky", Assert.Single(Workspaces.Remove(all, "účty")).Name);
    }

    [Fact]
    public void Survives_settings_json_with_two_panes()
    {
        var session = new WindowSession([new TabSession(@"C:\a", @"C:\", "List", @"D:\b", null, true)], 0);
        var copy = JsonSerializer.Deserialize<List<Workspace>>(JsonSerializer.Serialize(Workspaces.Save([], "Účty", session)))!;
        Assert.Equal(session.Tabs[0], copy[0].Window.Tabs[0]);
    }
}
