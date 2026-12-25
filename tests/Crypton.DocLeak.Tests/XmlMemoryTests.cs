using System.IO.Compression;
using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

/// <summary>Bulgu: küçük bir belgedeki aşırı derin ya da aşırı çok öznitelikli XML gigabaytlarca bellek harcatıyordu.</summary>
[Collection("Tek başına")]
public class XmlMemoryTests
{
    private static byte[] Repeat(string text, int count) => Encoding.ASCII.GetBytes(new StringBuilder().Insert(0, text, count).ToString());

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Derin_ya_da_cok_oznitelikli_XML_sinirda_durur(bool deep)
    {
        byte[] part = deep
            ? Bytes("<coreProperties>", Repeat("<a>", 5_000_000))
            : Bytes("<coreProperties><a ", Encoding.ASCII.GetBytes(string.Concat(Enumerable.Range(0, 2_500_000).Select(i => $"a{i}=\"\" "))), "/></coreProperties>");
        var file = ZipBytes(("[Content_Types].xml", Encoding.UTF8.GetBytes(Types)), ("word/document.xml", Encoding.UTF8.GetBytes(Body)), ("docProps/core.xml", part));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var row = Read("a.docx", file);
        var used = (GC.GetAllocatedBytesForCurrentThread() - before) >> 20;
        Assert.True(used < 300, $"{used} MB, dosya {file.Length >> 10} KB, {row.Problem?.Title}");
        Assert.Equal(FileProblem.Limited, row.Problem);
    }
}
