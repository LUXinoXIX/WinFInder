using Finder.Core.Operations;

namespace Finder.Core.Tests;

public sealed class DropRulesTests
{
    private static DropAction D(string[] sources, string target, bool ctrl = false, bool shift = false, bool alt = false) =>
        DropRules.Decide(sources, target, ctrl, shift, alt);

    [Fact]
    public void SameDisk_Moves() => Assert.Equal(DropAction.Move, D(new[] { @"C:\a\x.txt" }, @"C:\b"));

    [Fact]
    public void OtherDisk_Copies() => Assert.Equal(DropAction.Copy, D(new[] { @"C:\a\x.txt" }, @"D:\b"));

    [Fact]
    public void OtherShare_Copies() => Assert.Equal(DropAction.Copy, D(new[] { @"\\Mac\Home\x.txt" }, @"\\Mac\Dropbox"));

    [Fact]
    public void SameShare_Moves() => Assert.Equal(DropAction.Move, D(new[] { @"\\Mac\Home\a\x.txt" }, @"\\mac\home\b"));

    [Fact]
    public void Modifiers()
    {
        Assert.Equal(DropAction.Copy, D(new[] { @"C:\a\x.txt" }, @"C:\b", ctrl: true));
        Assert.Equal(DropAction.Move, D(new[] { @"C:\a\x.txt" }, @"D:\b", shift: true));
        Assert.Equal(DropAction.Link, D(new[] { @"C:\a\x.txt" }, @"C:\b", alt: true));
        Assert.Equal(DropAction.Link, D(new[] { @"C:\a\x.txt" }, @"C:\b", ctrl: true, shift: true));
    }

    [Fact]
    public void IntoItself_OrDescendant_IsRefused()
    {
        Assert.Equal(DropAction.None, D(new[] { @"C:\a" }, @"C:\a"));
        Assert.Equal(DropAction.None, D(new[] { @"C:\a" }, @"C:\a\b\c", ctrl: true));
        Assert.Equal(DropAction.Move, D(new[] { @"C:\a" }, @"C:\ab"));   // „ab" nie je podpriečinok „a"
    }

    [Fact]
    public void SameFolder_IsNoop_ButCtrlDuplicates()
    {
        Assert.Equal(DropAction.None, D(new[] { @"C:\a\x.txt" }, @"C:\a\"));
        Assert.Equal(DropAction.Copy, D(new[] { @"C:\a\x.txt" }, @"C:\a", ctrl: true));
        Assert.Equal(DropAction.None, D(new[] { @"C:\x.txt" }, @"C:\"));
    }

    [Fact]
    public void VirtualTarget_IsRefused() => Assert.Equal(DropAction.None, D(new[] { @"C:\a\x.txt" }, "shell:RecycleBinFolder"));
}

public sealed class UndoStackTests
{
    [Fact]
    public void LastIn_FirstOut_WithCapacity()
    {
        var stack = new UndoStack();
        for (var i = 0; i < UndoStack.Capacity + 5; i++) stack.Push(new Renamed($@"C:\{i}", $@"C:\{i}b"));
        Assert.Equal(UndoStack.Capacity, stack.Count);
        Assert.Equal(new Renamed(@"C:\54", @"C:\54b"), stack.Pop());
        Assert.Equal(new Renamed(@"C:\53", @"C:\53b"), stack.Peek);
    }

    [Fact]
    public void EmptyChanges_AreNotPushed()
    {
        var stack = new UndoStack();
        stack.Push(new Created(Array.Empty<string>(), "Kopírovať"));
        Assert.Null(stack.Pop());
    }

    [Fact]
    public void Inverses()
    {
        var moved = new Moved(new[] { (@"C:\a\x", @"D:\x") });
        Assert.Equal(new[] { (@"D:\x", @"C:\a\x") }, ((Moved)UndoStack.Inverse(moved)).Items);
        Assert.Equal(new Renamed("b", "a"), UndoStack.Inverse(new Renamed("a", "b")));
        Assert.False(((Rotated)UndoStack.Inverse(new Rotated(new[] { @"C:\a.jpg" }, Clockwise: true))).Clockwise);
        Assert.IsType<Recycled>(UndoStack.Inverse(new Created(new[] { @"C:\k" }, "Kopírovať")));
    }

    [Fact]
    public void Titles_AreSlovak()
    {
        Assert.Equal("Presunúť „x.txt“", new Moved(new[] { (@"C:\a\x.txt", @"C:\b\x.txt") }).Title);
        Assert.Equal("Kopírovať 3 položky", new Created(new[] { "a", "b", "c" }, "Kopírovať").Title);
    }

    [Fact]
    public void Added_FindsRenamedCopies() =>
        Assert.Equal(new[] { @"C:\b\x (2).txt" }, UndoStack.Added(@"C:\b\", new[] { "x.txt" }, new[] { "X.txt", "x (2).txt" }));
}

public sealed class RecycleInfoTests
{
    private static byte[] V2(string path, DateTimeOffset when)
    {
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes(2L));
        bytes.AddRange(BitConverter.GetBytes(1234L));
        bytes.AddRange(BitConverter.GetBytes(when.ToFileTime()));
        bytes.AddRange(BitConverter.GetBytes(path.Length + 1));
        bytes.AddRange(System.Text.Encoding.Unicode.GetBytes(path + "\0"));
        return bytes.ToArray();
    }

    [Fact]
    public void ParsesVersion2()
    {
        var when = new DateTimeOffset(2026, 11, 28, 18, 30, 0, TimeSpan.Zero);
        var info = RecycleInfo.Parse(V2(@"C:\Users\Ján\Dokumenty\návrh.txt", when));
        Assert.Equal(@"C:\Users\Ján\Dokumenty\návrh.txt", info!.OriginalPath);
        Assert.Equal(when, info.Deleted.ToUniversalTime());
    }

    [Fact]
    public void Garbage_IsNull()
    {
        Assert.Null(RecycleInfo.Parse(new byte[10]));
        Assert.Null(RecycleInfo.Parse(new byte[40]));   // verzia 0
    }

    [Fact]
    public void DataFileName() => Assert.Equal("$RAB12CD.txt", RecycleInfo.DataFileName("$IAB12CD.txt"));
}
