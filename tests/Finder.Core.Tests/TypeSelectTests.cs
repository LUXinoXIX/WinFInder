using Finder.Core.Navigation;
using Xunit;

namespace Finder.Core.Tests;

public class TypeSelectTests
{
    private static readonly string[] Names = ["Archív", "Dokumenty", "Dovolenka 2026", "faktúra.pdf", "Škola", "skript.ps1", "Zmluva.docx"];
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Prefix_typed_quickly_selects_match()
    {
        var ts = new TypeSelect();
        Assert.Equal(1, ts.Type(Names, -1, "d", T0));
        Assert.Equal(1, ts.Type(Names, 1, "o", T0.AddMilliseconds(200)));
        Assert.Equal(2, ts.Type(Names, 1, "v", T0.AddMilliseconds(400)));
    }

    [Fact]
    public void Ignores_case_and_diacritics()
    {
        var ts = new TypeSelect();
        Assert.Equal(4, ts.Type(Names, -1, "Sk", T0));
        ts.Reset();
        Assert.Equal(3, ts.Type(Names, -1, "fakt", T0));
        ts.Reset();
        Assert.Equal(0, ts.Type(Names, -1, "archiv", T0));
    }

    [Fact]
    public void Pause_starts_new_search()
    {
        var ts = new TypeSelect();
        Assert.Equal(1, ts.Type(Names, -1, "d", T0));
        Assert.Equal(6, ts.Type(Names, 1, "z", T0.AddSeconds(2)));
    }

    [Fact]
    public void Same_letter_cycles_through_items()
    {
        var ts = new TypeSelect();
        Assert.Equal(4, ts.Type(Names, -1, "s", T0));
        Assert.Equal(5, ts.Type(Names, 4, "s", T0.AddMilliseconds(200)));
        Assert.Equal(4, ts.Type(Names, 5, "s", T0.AddMilliseconds(400)));
    }

    [Fact]
    public void Single_letter_after_pause_moves_to_next_item_with_that_letter()
    {
        var ts = new TypeSelect();
        Assert.Equal(2, ts.Type(Names, 1, "d", T0));
    }

    [Fact]
    public void No_match_keeps_selection_and_space_counts_while_typing()
    {
        var ts = new TypeSelect();
        Assert.Equal(-1, ts.Type(Names, 2, "q", T0));
        Assert.Equal(-1, new TypeSelect().Type(Names, 2, " ", T0));
        var typing = new TypeSelect();
        typing.Type(Names, -1, "dovolenka", T0);
        Assert.True(typing.IsActive(T0.AddMilliseconds(500)));
        Assert.Equal(2, typing.Type(Names, 2, " ", T0.AddMilliseconds(500)));
        Assert.False(typing.IsActive(T0.AddSeconds(3)));
    }
}
