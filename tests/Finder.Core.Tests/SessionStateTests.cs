using Finder.Core.Tabs;
using Xunit;

namespace Finder.Core.Tests;

public class SessionStateTests
{
    [Fact]
    public void Prepare_drops_missing_places_and_keeps_active_tab()
    {
        var saved = new List<WindowSession>
        {
            new([new(@"C:\a"), new(@"C:\zmazane"), new(@"C:\b", @"C:\", "List")], Active: 2),
            new([new(@"X:\odpojene")]),
            new([new(@"C:\c", @"X:\odpojene")]),
        };
        var result = SessionState.Prepare(saved, p => !p.Contains("zmazane") && !p.StartsWith("X:"));

        Assert.Equal(2, result.Count);
        Assert.Equal([@"C:\a", @"C:\b"], result[0].Tabs.Select(t => t.Path));
        Assert.Equal(1, result[0].Active);
        Assert.Equal("List", result[0].Tabs[1].View);
        Assert.Equal(@"C:\", result[0].Tabs[1].Root);
        Assert.Null(result[1].Tabs[0].Root);
    }

    [Fact]
    public void Prepare_keeps_second_pane_only_when_it_exists()
    {
        var saved = new List<WindowSession>
        {
            new([new(@"C:\a", Second: @"C:\b", SecondRoot: @"X:\", SecondActive: true, SecondView: "Icons"),
                 new(@"C:\c", Second: @"X:\odpojene", SecondActive: true, SecondView: "List")]),
        };
        var tabs = SessionState.Prepare(saved, p => !p.StartsWith("X:"))[0].Tabs;
        Assert.Equal(@"C:\b", tabs[0].Second);
        Assert.Null(tabs[0].SecondRoot);
        Assert.True(tabs[0].SecondActive);
        Assert.Equal("Icons", tabs[0].SecondView);
        Assert.Null(tabs[1].Second);
        Assert.Null(tabs[1].SecondView);
        Assert.False(tabs[1].SecondActive);
    }

    [Fact]
    public void Prepare_moves_active_when_active_tab_is_missing()
    {
        var saved = new List<WindowSession> { new([new(@"C:\a"), new(@"C:\zmazane")], Active: 1) };
        var result = SessionState.Prepare(saved, p => !p.Contains("zmazane"));
        Assert.Equal(0, result[0].Active);
    }

    [Fact]
    public void Prepare_handles_null_errors_and_limits()
    {
        Assert.Empty(SessionState.Prepare(null, _ => true));
        Assert.Empty(SessionState.Prepare([new([new(@"\\server\share")])], _ => throw new IOException()));
        var many = Enumerable.Range(0, 20).Select(i => new WindowSession([new($@"C:\{i}")])).ToList();
        Assert.Equal(SessionState.MaxWindows, SessionState.Prepare(many, _ => true).Count);
    }

    [Fact]
    public void Parse_reads_test_notation()
    {
        var windows = SessionState.Parse(@"C:\a|*C:\b ; D:\");
        Assert.Equal(2, windows.Count);
        Assert.Equal(1, windows[0].Active);
        Assert.Equal(@"C:\b", windows[0].Tabs[1].Path);
        Assert.Equal(@"D:\", windows[1].Tabs[0].Path);
    }
}
