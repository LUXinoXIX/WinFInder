using Finder.Core.Search;
using Finder.Core.Storage;

namespace Finder.Core.Tests;

public sealed class CommandAndChecksumTests
{
    [Fact]
    public void Commands_match_without_diacritics_and_word_starts_come_first()
    {
        var all = new[] { "Skryť priečinok", "Nový priečinok", "Čo zaberá miesto", "Priečinok zmazať", "Zoznam" };
        Assert.Equal("Priečinok zmazať", CommandSearch.Rank(all, c => c, "prieci")[0]);
        Assert.Equal(new[] { "Nový priečinok" }, CommandSearch.Rank(all, c => c, "nov pri"));
        Assert.Equal(all, CommandSearch.Rank(all, c => c, " "));
        Assert.Empty(CommandSearch.Rank(all, c => c, "xyz"));
    }

    [Fact]
    public async Task Sha256_of_known_text()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "abc");
            var hash = await FileChecksum.Sha256Async(path);
            Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);
            Assert.True(FileChecksum.Matches(hash, " BA7816BF 8F01CFEA 414140DE5DAE2223B00361A396177A9CB410FF61F20015AD  subor.iso\n"));
            Assert.False(FileChecksum.Matches(hash, "ba78"));
            Assert.False(FileChecksum.Matches(hash, ""));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
