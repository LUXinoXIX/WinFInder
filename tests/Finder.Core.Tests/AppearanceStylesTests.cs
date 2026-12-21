using Finder.Core.Appearance;
using Xunit;

namespace Finder.Core.Tests;

public sealed class AppearanceStylesTests
{
    [Theory]
    [InlineData(null, "classic")]
    [InlineData("", "classic")]
    [InlineData("neznámy", "classic")]
    [InlineData("fluent", "fluent")]
    [InlineData("HYBRID", "hybrid")]
    [InlineData(" compact ", "compact")]
    public void Get_FallsBackToClassic(string? id, string expected) => Assert.Equal(expected, AppearanceStyles.Get(id).Id);

    [Fact]
    public void Ids_AreUnique() =>
        Assert.Equal(AppearanceStyles.All.Count, AppearanceStyles.All.Select(s => s.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    [Fact]
    public void Classic_KeepsDesignTokens()
    {
        // design/tokens.json: row 30, sidebarRow 32, radius.button 4, radius.field 6
        var c = AppearanceStyles.Classic;
        Assert.Equal((30d, 32d, 4d, 6d), (c.RowHeight, c.SidebarRowHeight, c.ControlRadius, c.FieldRadius));
        Assert.False(c.HasOverlay);
        Assert.True(c.SelectionPill);
    }

    [Fact]
    public void AllStyles_HaveUsableSizes()
    {
        foreach (var s in AppearanceStyles.All)
        {
            Assert.InRange(s.RowHeight, 22, 40);
            Assert.InRange(s.ListRowHeight, 22, 40);
            Assert.InRange(s.SidebarRowHeight, 24, 40);
            Assert.True(s.FieldRadius <= 16, $"{s.Id}: pole má výšku 32, zaoblenie nad 16 nedáva zmysel");
            Assert.True(s.RowRadius * 2 <= s.RowHeight, s.Id);
        }
    }

    [Fact]
    public void Hybrid_FloatsSidebarAndUsesSolidSelection()
    {
        var h = AppearanceStyles.Hybrid;
        Assert.True(h.SidebarInset > 0 && h.SidebarRadius > 0);
        Assert.False(h.SelectionPill);
    }

    [Fact]
    public void Classic_ChangesNoLayout()
    {
        var c = AppearanceStyles.Classic;
        Assert.False(c.ColumnHeaders || c.RowDetails || c.TabsBelowToolbar || c.Mica);
    }

    [Fact]
    public void LayoutFeatures_BelongToTheirStyles()
    {
        Assert.True(AppearanceStyles.Compact.ColumnHeaders && AppearanceStyles.Compact.RowDetails);
        Assert.True(AppearanceStyles.Hybrid.TabsBelowToolbar);
        Assert.True(AppearanceStyles.Fluent.Mica);
        Assert.Single(AppearanceStyles.All, s => s.TabsBelowToolbar);
    }
}
