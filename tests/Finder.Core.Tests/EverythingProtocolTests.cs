using System.Text;
using Finder.Core.Search;

namespace Finder.Core.Tests;

public sealed class EverythingProtocolTests
{
    [Fact]
    public void Search_text_limits_folder_and_name()
    {
        Assert.Equal("path:\"D:\\Moje veci\\\" nopath:\"faktura\" nopath:\"a|b\"", EverythingProtocol.SearchText(@"D:\Moje veci\", ["faktura", "a|b"]));
        Assert.Equal("path:\"C:\\\"", EverythingProtocol.SearchText(@"C:\", []));
        Assert.Null(EverythingProtocol.SearchText(@"C:\", ["*.pdf"]));
    }

    [Fact]
    public void Query_has_header_and_terminated_text()
    {
        var bytes = EverythingProtocol.BuildQuery(0x1234, 7, "áb", 100);
        Assert.Equal(28 + 6, bytes.Length);
        Assert.Equal(new[] { 0x1234, 7, 0, 0, 100, 4, 1 }, Enumerable.Range(0, 7).Select(i => BitConverter.ToInt32(bytes, i * 4)));
        Assert.Equal("áb\0", Encoding.Unicode.GetString(bytes, 28, 6));
    }

    [Fact]
    public void Reply_is_parsed_and_damaged_data_rejected()
    {
        string[] paths = [@"C:\a\Súbor.txt", @"C:\b"];
        var data = Reply(9, paths);
        var reply = EverythingProtocol.ParseReply(data)!;
        Assert.Equal(9, reply.Total);
        Assert.Equal(paths, reply.Paths);
        Assert.Null(EverythingProtocol.ParseReply(data.AsSpan(0, data.Length - 8)));
        Assert.Null(EverythingProtocol.ParseReply(data.AsSpan(0, 24)));
        Assert.Null(EverythingProtocol.ParseReply([]));
    }

    [Fact]
    public void Results_follow_finder_rules()
    {
        string[] found =
        [
            @"C:\u\x\y\faktura.pdf", @"C:\u\Faktúra.pdf", @"C:\u2\faktura.pdf", @"C:\u\faktury\iné.txt",
            @"C:\u\AppData\Local\faktura.log", @"C:\u\.git\faktura", @"C:\u\x\.faktura",
        ];
        var query = SearchQuery.Parse("faktura");
        var asked = new List<string>();
        bool Hidden(string folder)
        {
            asked.Add(folder);
            return folder == @"C:\u\AppData";
        }
        Assert.Equal(new[] { @"C:\u\Faktúra.pdf", @"C:\u\x\y\faktura.pdf" }, EverythingProtocol.Select(@"C:\u", query, found, Hidden));
        Assert.Equal(asked.Count, asked.Distinct().Count());
        Assert.Equal(5, EverythingProtocol.Select(@"C:\u\", query, found, null).Count());
    }

    private static byte[] Reply(int total, string[] paths)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        foreach (var value in new[] { total, paths.Length, 0, 4, 1 }) writer.Write(value);
        var offset = 20 + paths.Length * 8;
        foreach (var path in paths)
        {
            writer.Write(0);
            writer.Write(offset);
            offset += 4 + (path.Length + 1) * 2;
        }
        foreach (var path in paths)
        {
            writer.Write(path.Length);
            writer.Write(Encoding.Unicode.GetBytes(path + "\0"));
        }
        return stream.ToArray();
    }
}
