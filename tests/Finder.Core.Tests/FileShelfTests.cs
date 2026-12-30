using System.IO.Compression;
using Finder.Core.Archives;
using Finder.Core.Operations;
using Finder.Core.Tabs;

namespace Finder.Core.Tests;

public sealed class FileShelfTests
{
    private static ShelfItem File_(string path) => new(path, false);
    private static ShelfItem Dir(string path) => new(path, true);

    [Fact]
    public void Add_SkipsDuplicates_AndReportsChange()
    {
        var shelf = new FileShelf();
        var changes = 0;
        shelf.Changed += (_, _) => changes++;
        Assert.Equal(2, shelf.Add(new[] { File_(@"C:\a\x.txt"), Dir(@"D:\b") }));
        Assert.Equal(0, shelf.Add(new[] { File_(@"c:\A\X.txt"), Dir(@"D:\b\") }));
        Assert.Equal(1, changes);
        shelf.Remove(new[] { @"C:\A\x.TXT" });
        Assert.Equal("b", Assert.Single(shelf.Items).Name);
        shelf.Clear();
        shelf.Clear();
        Assert.Equal(3, changes);
    }

    [Fact]
    public void Relocate_FollowsRenamesAndMovedParents()
    {
        var shelf = new FileShelf(new[] { File_(@"C:\a\x.txt"), File_(@"C:\ab\y.txt") });
        shelf.Relocate(new[] { (@"C:\a", @"D:\n") });
        Assert.Equal(new[] { @"D:\n\x.txt", @"C:\ab\y.txt" }, shelf.Items.Select(i => i.Path));
        shelf.Relocate(new[] { (@"D:\n\x.txt", @"C:\ab\y.txt"), (@"C:\ab\y.txt", @"D:\n\x.txt") });
        Assert.Equal(new[] { @"C:\ab\y.txt", @"D:\n\x.txt" }, shelf.Items.Select(i => i.Path));
        shelf.RemoveTree(new[] { @"D:\n" });
        Assert.Equal("y.txt", Assert.Single(shelf.Items).Name);
    }

    [Fact]
    public void TopLevel_LeavesOutItemsInsideAnotherFolder()
    {
        var shelf = new FileShelf(new[] { File_(@"C:\a\x.txt"), Dir(@"C:\a"), File_(@"C:\ab\y.txt") });
        Assert.Equal(new[] { @"C:\a", @"C:\ab\y.txt" }, shelf.TopLevel().Select(i => i.Path));
    }

    [Fact]
    public void Plan_NumbersSameNames_AndSkipsItemsAlreadyThere()
    {
        var items = new[] { File_(@"C:\a\f.jpg"), File_(@"C:\b\F.jpg"), File_(@"C:\c\f (2).jpg"), File_(@"C:\t\here.txt"), Dir(@"C:\x\v1.0"), Dir(@"C:\y\v1.0") };
        Assert.Equal(new[]
        {
            (@"C:\a\f.jpg", "f.jpg"), (@"C:\b\F.jpg", "F (4).jpg"), (@"C:\c\f (2).jpg", "f (2).jpg"),
            (@"C:\x\v1.0", "v1.0"), (@"C:\y\v1.0", "v1.0 (2)"),
        }, FileShelf.Plan(items, @"C:\t\", new[] { "here.txt", "f (3).jpg" }));
    }

    [Fact]
    public void Zip_PacksItemsFromDifferentFolders_WithoutLeftovers()
    {
        var root = Directory.CreateTempSubdirectory("shelf").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "a", "in"));
            Directory.CreateDirectory(Path.Combine(root, "out"));
            File.WriteAllText(Path.Combine(root, "a", "in", "x.txt"), "x");
            File.WriteAllText(Path.Combine(root, "y.txt"), "y");
            var zip = Path.Combine(root, "out", "z.zip");
            ZipCreator.Create(new[] { (Path.Combine(root, "a"), "a"), (Path.Combine(root, "y.txt"), "y (2).txt") }, zip);
            using (var archive = ZipFile.OpenRead(zip))
                Assert.Equal(new[] { "a/", "a/in/", "a/in/x.txt", "y (2).txt" }, archive.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
            // Existujúci archív sa neprepíše a po chybe neostane dočasný súbor.
            Assert.ThrowsAny<IOException>(() => ZipCreator.Create(new[] { (Path.Combine(root, "y.txt"), "y.txt") }, zip));
            Assert.Single(Directory.GetFileSystemEntries(Path.Combine(root, "out")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

public sealed class RedoTests
{
    private static readonly Moved Move = new(new[] { (@"C:\a\x", @"D:\x"), (@"C:\a\y", @"D:\y") });

    [Fact]
    public void Undone_CanBeRedone_UntilANewOperation()
    {
        var stack = new UndoStack();
        var first = new Renamed(@"C:\1", @"C:\1b");
        var second = new Renamed(@"C:\2", @"C:\2b");
        stack.Push(first);
        stack.Push(second);
        stack.PushUndone(stack.Pop());
        stack.PushUndone(stack.Pop());
        Assert.Equal(first, stack.PeekRedo);
        stack.PushRedone(stack.PopRedo());
        Assert.Equal(first, stack.Peek);
        Assert.Equal(second, stack.PeekRedo);
        stack.Push(new Renamed(@"C:\3", @"C:\3b"));
        Assert.Null(stack.PopRedo());
    }

    [Fact]
    public void Confirm_KeepsOnlyWhatReallyHappened()
    {
        var undone = (Moved)UndoStack.Confirm(Move, applied: false, p => p == @"C:\a\x")!;
        Assert.Equal(new[] { (@"C:\a\x", @"D:\x") }, undone.Items);
        Assert.Null(UndoStack.Confirm(Move, applied: true, _ => false));
        var created = new Created(new[] { @"C:\k", @"C:\l" }, "Kopírovať");
        var back = (Created)UndoStack.Confirm(created, applied: false, p => p == @"C:\k")!;
        Assert.Equal(new[] { @"C:\l" }, back.Paths);
        Assert.Equal("Kopírovať", back.Verb);
        Assert.Null(UndoStack.Confirm(new Recycled(new[] { @"C:\k" }), applied: false, _ => false));
        Assert.NotNull(UndoStack.Confirm(new Recycled(new[] { @"C:\k" }), applied: true, _ => false));
    }

    /// <summary>Opakovať = opačná operácia k opačnej: nový súbor sa obnoví z Koša, zmazaný ide znova do Koša.</summary>
    [Fact]
    public void InverseOfInverse_IsTheRedo()
    {
        Assert.Equal(Move.Items, ((Moved)UndoStack.Inverse(UndoStack.Inverse(Move))).Items);
        Assert.IsType<Created>(UndoStack.Inverse(UndoStack.Inverse(new Created(new[] { @"C:\k" }, "Kopírovať"))));
        Assert.IsType<Recycled>(UndoStack.Inverse(UndoStack.Inverse(new Recycled(new[] { @"C:\k" }))));
    }
}

public sealed class ClosedTabsTests
{
    [Fact]
    public void LastClosed_ComesBackFirst()
    {
        var closed = new ClosedTabs();
        Assert.Null(closed.Take());
        closed.AddTab(new TabSession(@"C:\a", @"C:\"), 2);
        closed.AddWindow(new WindowSession(new List<TabSession> { new(@"C:\b"), new(@"C:\c") }, 1));
        closed.AddWindow(new WindowSession(new List<TabSession>()));
        var window = closed.Take()!;
        Assert.Null(window.Index);
        Assert.Equal(2, window.Session.Tabs.Count);
        var tab = closed.Take()!;
        Assert.Equal(2, tab.Index);
        Assert.Equal(@"C:\a", tab.Session.Tabs[0].Path);
    }

    [Fact]
    public void Capacity_DropsTheOldest()
    {
        var closed = new ClosedTabs();
        for (var i = 0; i < ClosedTabs.Capacity + 3; i++) closed.AddTab(new TabSession($@"C:\{i}"), 0);
        Assert.Equal(ClosedTabs.Capacity, closed.Count);
        Assert.Equal(@"C:\22", closed.Take()!.Session.Tabs[0].Path);
    }

    [Fact]
    public void Reopened_GoesToItsOldPlace()
    {
        var tabs = new TabList<string>();
        tabs.Add("a");
        tabs.Add("b");
        tabs.Insert(0, "c");
        Assert.Equal(new[] { "c", "a", "b" }, tabs.Tabs);
        Assert.Equal("c", tabs.Active);
        tabs.Insert(9, "d");
        Assert.Equal("d", tabs.Tabs[^1]);
    }
}
