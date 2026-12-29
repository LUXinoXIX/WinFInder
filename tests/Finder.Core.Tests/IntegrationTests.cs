using Finder.Core.Integration;
using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public sealed class LaunchRequestTests
{
    private static LaunchRequest? Parse(params string[] args) => LaunchRequest.Parse(args, p => p.EndsWith(".txt"));

    [Fact]
    public void NoArgs_IsNull() => Assert.Null(Parse());

    [Fact]
    public void FinderOptions_AreIgnored() => Assert.Null(Parse("--open", @"C:\x", "--theme", "dark", "--quicklook"));

    [Fact]
    public void Folder() => Assert.Equal(new LaunchRequest(@"C:\Users\Me\Dokumenty", null), Parse(@"C:\Users\Me\Dokumenty"));

    [Fact]
    public void Drive_WithoutBackslash() => Assert.Equal(new LaunchRequest(@"D:\", null), Parse("D:"));

    [Fact]
    public void File_OpensParentAndSelects() =>
        Assert.Equal(new LaunchRequest(@"C:\a", "b.txt"), Parse(@"C:\a\b.txt"));

    [Theory]
    [InlineData(@"/select,C:\a b\c.doc")]
    [InlineData(@"/select,""C:\a b\c.doc""")]
    public void ExplorerSelect_OneArg(string arg) => Assert.Equal(new LaunchRequest(@"C:\a b", "c.doc"), Parse(arg));

    [Fact]
    public void ExplorerSelect_SplitArgs() => Assert.Equal(new LaunchRequest(@"C:\a b", "c"), Parse("/select,", @"C:\a b\c"));

    [Fact]
    public void ExplorerSwitches_AreSkipped() => Assert.Equal(new LaunchRequest(@"C:\x", null), Parse("/e,", "/n,", @"C:\x"));

    [Theory]
    [InlineData("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", VirtualPlaces.ThisPc)]
    [InlineData("::{B2B4A4D1-2754-4140-A2EB-9A76D9D7CDC6}", VirtualPlaces.Linux)]
    [InlineData("shell:::{645FF040-5081-101B-9F08-00AA002F954E}", VirtualPlaces.RecycleBin)]
    [InlineData("shell:NetworkPlacesFolder", VirtualPlaces.Network)]
    public void VirtualPlaces_AreMapped(string arg, string place) => Assert.Equal(new LaunchRequest(place, null), Parse(arg));

    [Fact]
    public void OnlySwitches_MeansHome() => Assert.Equal(new LaunchRequest(null, null), Parse("/n"));
}

public sealed class ExplorerReplacementTests
{
    private const string Exe = @"C:\Apps\Finder\FinderForWindows.exe";

    [Fact]
    public void Values_OnlyHkcuClasses_AndQuotedCommand()
    {
        var values = ExplorerReplacement.Values(Exe);
        Assert.All(values, v => Assert.StartsWith(@"Software\Classes\", v.Key));
        Assert.Contains(values, v => v.Key == @"Software\Classes\Directory\shell\FinderForWindows\command" && v.Value == $"\"{Exe}\" \"%1\"");
        Assert.Contains(values, v => v.Key == @"Software\Classes\Directory\shell" && v.Name == "" && v.Value == "FinderForWindows");
        Assert.Contains(values, v => v.Key.EndsWith(@"opennewwindow\command") && v.Name == "DelegateExecute" && v.Value == "");
    }

    [Fact]
    public void IsApplied_DetectsMovedExe()
    {
        var store = ExplorerReplacement.Values(Exe).ToDictionary(v => (v.Key, v.Name), v => v.Value);
        string? Read(string k, string n) => store.GetValueOrDefault((k, n));
        Assert.True(ExplorerReplacement.IsApplied(Read, Exe));
        Assert.False(ExplorerReplacement.IsApplied(Read, @"D:\Iné\FinderForWindows.exe"));
    }

    [Fact]
    public void RestoreScript_DeletesEveryOwnedKey_AndUsesCrlf()
    {
        var script = ExplorerReplacement.RestoreScript();
        foreach (var key in ExplorerReplacement.OwnedKeys()) Assert.Contains($"reg delete \"HKCU\\{key}\" /f", script);
        Assert.DoesNotContain("HKLM", script);
        Assert.All(script, c => Assert.True(c < 128, "cmd skript musí byť ASCII"));
        Assert.DoesNotContain("\r\r", script);
        Assert.Equal(script.Split('\n').Length - 1, script.Split("\r\n").Length - 1);
    }
}
