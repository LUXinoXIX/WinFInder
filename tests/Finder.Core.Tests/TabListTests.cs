using Finder.Core.Tabs;

namespace Finder.Core.Tests;

public class TabListTests
{
    [Fact]
    public void New_tab_goes_right_after_the_active_one_and_becomes_active()
    {
        var tabs = new TabList<string>();
        tabs.Add("a");
        tabs.Add("b");
        tabs.Activate(0);
        tabs.Add("c");
        Assert.Equal(new[] { "a", "c", "b" }, tabs.Tabs);
        Assert.Equal("c", tabs.Active);
    }

    [Fact]
    public void Closing_the_active_tab_activates_the_right_neighbour_then_the_left()
    {
        var tabs = new TabList<string>();
        tabs.Add("a");
        tabs.Add("b");
        tabs.Add("c");
        tabs.Activate(1);
        Assert.True(tabs.Close(1));
        Assert.Equal("c", tabs.Active);
        Assert.True(tabs.Close(1));
        Assert.Equal("a", tabs.Active);
        Assert.False(tabs.Close(0));
        Assert.Single(tabs.Tabs);
    }

    [Fact]
    public void Closing_a_tab_left_of_the_active_keeps_the_active_tab()
    {
        var tabs = new TabList<string>();
        tabs.Add("a");
        tabs.Add("b");
        tabs.Add("c");
        tabs.Close(0);
        Assert.Equal("c", tabs.Active);
    }

    [Fact]
    public void Next_and_previous_wrap_around()
    {
        var tabs = new TabList<string>();
        tabs.Add("a");
        tabs.Add("b");
        tabs.ActivateNext();
        Assert.Equal("a", tabs.Active);
        tabs.ActivateNext(-1);
        Assert.Equal("b", tabs.Active);
    }
}
