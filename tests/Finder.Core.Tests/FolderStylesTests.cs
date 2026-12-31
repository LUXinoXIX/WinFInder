using Finder.Core.Appearance;

namespace Finder.Core.Tests;

public sealed class FolderStylesTests
{
    [Fact]
    public void Style_follows_a_renamed_folder_with_its_subfolders()
    {
        var styles = new FolderStyles();
        styles.Set([@"C:\Praca\", @"C:\Praca\Fotky", @"C:\Praca2"], s => s with { Color = "#FF0000" });
        styles.Move(@"C:\praca", @"D:\Robota");
        Assert.Equal("#FF0000", styles.Get(@"D:\Robota\Fotky")!.Color);
        Assert.NotNull(styles.Get(@"C:\Praca2"));
        Assert.Null(styles.Get(@"C:\Praca"));
        styles.Remove(@"D:\Robota");
        Assert.Equal(new[] { @"C:\Praca2" }, styles.Items.Keys);
    }

    [Fact]
    public void Clearing_both_removes_the_entry()
    {
        var styles = new FolderStyles();
        var changes = 0;
        styles.Changed += (_, _) => changes++;
        styles.Set([@"C:\a"], s => s with { Symbol = "★" });
        styles.Set([@"C:\a"], s => s with { Symbol = null });
        Assert.Empty(styles.Items);
        Assert.Equal(2, changes);
    }
}
