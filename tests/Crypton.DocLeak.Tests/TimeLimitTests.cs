using System.Diagnostics;

namespace Crypton.DocLeak.Tests;

/// <summary>Bulgu: aynı büyük değere binlerce kez başvuran dosyada süre sınırı ve Durdur işlemiyordu.</summary>
[Collection("Tek başına")]
public class TimeLimitTests
{
    private static void StopsInTime(string name, DocType type, byte[] data)
    {
        var rules = new LeakRules(new AliasBook());
        var watch = Stopwatch.StartNew();
        DocScanner.ReadFile(new("Klasör", name, type, () => new MemoryStream(data)), rules, new ReadBudget(default, maxTime: TimeSpan.FromSeconds(1)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(4), $"{watch.Elapsed.TotalSeconds:0.0} sn");
        Assert.Equal(FileProblem.Limited, rules.Problem);
    }

    private const string Head = "%PDF-1.7\n", End = "\nstartxref\n0\n%%EOF\n";

    [Fact]
    public void Info_ayni_metne_cok_kez_basvurursa_durur()
    {
        var keys = string.Concat(Enumerable.Range(0, 30_000).Select(i => $"/k{i} 1 0 R"));
        StopsInTime("a.pdf", DocType.Pdf, Helpers.Bytes(Head, "1 0 obj(", string.Concat(Enumerable.Repeat("a@b.c ", 5000)), ")endobj\n2 0 obj<<", keys, ">>endobj\ntrailer<</Info 2 0 R>>", End));
    }

    [Fact]
    public void Paketteki_nesneler_ayni_yeri_gosterirse_durur()
    {
        const int count = 2000;
        var head = string.Concat(Enumerable.Range(1, count).Select(i => $"{i} 0 "));
        var random = new Random(1);
        var text = new string([.. Enumerable.Range(0, 4_000_000).Select(_ => (char)random.Next('a', 'z'))]);
        var pack = Helpers.Deflate(Encoding.ASCII.GetBytes(head + "(" + text + ")"));
        StopsInTime("a.pdf", DocType.Pdf, Helpers.Bytes(Head, $"9 0 obj<</Type/ObjStm/N {count}/First {head.Length}/Filter/FlateDecode/Length {pack.Length}>>stream\n", pack, "\nendstream endobj\ntrailer<<>>", End));
    }

    [Fact]
    public void PDF_icindeki_uzun_XMP_durur()
    {
        var xmp = "<x>" + string.Concat(Enumerable.Repeat("<a>b@c.d e.local</a>", 1_000_000)) + "</x>";
        StopsInTime("a.pdf", DocType.Pdf, Helpers.Bytes(Head, $"1 0 obj<</Type/Metadata/Subtype/XML/Length {xmp.Length}>>stream\n", xmp, "\nendstream endobj\ntrailer<<>>", End));
    }

    /// <summary>Desenler düşman metinde de kısa sürede biter.</summary>
    [Theory]
    [InlineData("a:")]
    [InlineData("a@")]
    [InlineData("a:b@ ")]
    [InlineData("//a:b")]
    [InlineData("\\\\a@")]
    [InlineData("a.local.")]
    [InlineData("C:\\#")]
    [InlineData("token")]
    [InlineData("a@b.c%")]
    [InlineData("x://a:")]
    public void Desenler_dusman_metinde_takilmaz(string piece)
    {
        var text = string.Concat(Enumerable.Repeat(piece, 32_000 / piece.Length));
        var rules = new LeakRules(new AliasBook());
        var watch = Stopwatch.StartNew();
        rules.Text(text, "x");
        rules.Person(text, "Yazar", "x");
        rules.Address(text, "x");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"{watch.Elapsed.TotalSeconds:0.0} sn");
    }

    [Fact]
    public void Fotografta_ayni_aciklamaya_basvuran_alanlar_durur()
    {
        // 1000 açıklama alanı aynı 50 KB metni gösterir.
        var tiff = new byte[65_000];
        "II*\0"u8.CopyTo(tiff);
        BitConverter.GetBytes(8).CopyTo(tiff, 4);
        BitConverter.GetBytes((ushort)1000).CopyTo(tiff, 8);
        for (var i = 0; i < 1000; i++)
        {
            var e = 10 + i * 12;
            BitConverter.GetBytes((ushort)0x010E).CopyTo(tiff, e);
            BitConverter.GetBytes((ushort)2).CopyTo(tiff, e + 2);
            BitConverter.GetBytes(50_000).CopyTo(tiff, e + 4);
            BitConverter.GetBytes(13_000).CopyTo(tiff, e + 8);
        }
        for (var i = 13_000; i < tiff.Length; i++) tiff[i] = (byte)"a@b.c "[i % 6];
        var size = tiff.Length + 8;
        StopsInTime("a.jpg", DocType.Photo, [0xFF, 0xD8, 0xFF, 0xE1, (byte)(size >> 8), (byte)size, .. "Exif\0\0"u8, .. tiff, 0xFF, 0xD9]);
    }
}
