using Finder.Core.Operations;
using Xunit;

namespace Finder.Core.Tests;

public class PaneTransferTests
{
    [Fact]
    public void Copy_and_move_to_another_folder()
    {
        Assert.True(PaneTransfer.CanCopy([@"C:\a\logo.png"], @"D:\b"));
        Assert.True(PaneTransfer.CanMove([@"C:\a\logo.png"], @"D:\b"));
    }

    [Fact]
    public void Same_folder_can_only_duplicate()
    {
        Assert.True(PaneTransfer.CanCopy([@"C:\a\logo.png"], @"C:\a"));
        Assert.False(PaneTransfer.CanMove([@"C:\a\logo.png"], @"C:\a"));
    }

    [Theory]
    [InlineData(@"C:\a")]
    [InlineData(@"C:\a\pod")]
    public void Folder_never_goes_into_itself(string target)
    {
        Assert.False(PaneTransfer.CanCopy([@"C:\a"], target));
        Assert.False(PaneTransfer.CanMove([@"C:\a"], target));
    }

    [Fact]
    public void Nothing_selected_or_no_real_target()
    {
        Assert.False(PaneTransfer.CanCopy([], @"D:\b"));
        Assert.False(PaneTransfer.CanCopy([@"C:\a"], null));
        Assert.False(PaneTransfer.CanMove([@"C:\a"], "shell:MyComputerFolder"));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public void Direction_follows_what_is_on_screen(bool secondActive, bool rightToLeft, bool right) =>
        Assert.Equal(right, PaneTransfer.TargetIsOnRight(secondActive, rightToLeft));
}
