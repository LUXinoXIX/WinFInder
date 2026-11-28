using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public class NavigationHistoryTests
{
    [Fact]
    public void Visiting_same_path_twice_adds_one_entry()
    {
        var h = new NavigationHistory();
        h.Visit(@"C:\A");
        h.Visit(@"c:\a\");
        Assert.False(h.CanGoBack);
    }

    [Fact]
    public void Back_and_forward_move_through_entries()
    {
        var h = new NavigationHistory();
        h.Visit(@"C:\A");
        h.Visit(@"C:\B");
        Assert.Equal(@"C:\A", h.Back());
        Assert.True(h.CanGoForward);
        Assert.Equal(@"C:\B", h.Forward());
        Assert.False(h.CanGoForward);
    }

    [Fact]
    public void Visit_after_back_drops_forward_entries()
    {
        var h = new NavigationHistory();
        h.Visit(@"C:\A");
        h.Visit(@"C:\B");
        h.Back();
        h.Visit(@"C:\C");
        Assert.False(h.CanGoForward);
        Assert.Equal(@"C:\A", h.Back());
    }
}
