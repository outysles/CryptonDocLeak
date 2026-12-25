using System.Diagnostics;
using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

/// <summary>Sonradan eklenen okuma yolları (PDF bağlantısı, sayfa içi yorum, Word alan kodu, sarılmış JPEG) aynı sınırlara ve adres temizliğine uyar.</summary>
[Collection("Tek başına")]
public class NewPathLimitTests
{
    private const string Head = "%PDF-1.7\n", End = "\ntrailer<<>>\nstartxref\n0\n%%EOF\n";

    private static FileRow Pdf(params object[] body) => Read("a.pdf", Bytes([Head, .. body, End]));

    private static FileRow Word(string body) => Read("a.docx", Docx(("word/footer1.xml", "<w:ftr xmlns:w=\"w\">" + body + "</w:ftr>")));

    private static void NoSecret(FileRow row)
    {
        var reals = row.Traces.Select(t => t.Real()).ToList();
        Assert.NotEmpty(reals); // sır atılır ama iz sessizce kaybolmaz
        foreach (var secret in new[] { "Parola", "ola1", "JETON" }) Assert.DoesNotContain(reals, r => r.Contains(secret, StringComparison.OrdinalIgnoreCase));
    }

    public static TheoryData<string> Secrets =>
    [
        "https://ali:Parola1@srv.ornek.lan/ortak?x=JETON",
        "https://ali%3AParola1%40srv.ornek.lan/ortak",
        "file:///C:/Users/a.ornek/x.docx?sig=JETON",
        "file:///C:/Users/a.ornek/x.docx%3Fsig=JETON",
        "file://ali:Parola1@ornek-srv/ortak/a.docx",
        "//ali:Parola1@srv.ornek.lan/ortak",
        "mailto:ali:Parola1@srv.ornek.lan",
    ];

    [Theory, MemberData(nameof(Secrets))]
    public void PDF_baglantisi_ve_sayfa_ici_yorumdaki_sir_gosterilmez(string address)
    {
        NoSecret(Pdf($"2 0 obj<</Annots[<</Subtype/Link/A<</S/URI/URI({address})>>>>]>>endobj"));
        NoSecret(Pdf($"2 0 obj<</Subtype/Link/A<</S/URI/URI 3 0 R>>>>endobj 3 0 obj({address})endobj"));
        NoSecret(Pdf($"2 0 obj<</Annots[<</A<</S/GoToR/F({address})>>>>]>>endobj"));
        NoSecret(Pdf($"2 0 obj<</Annots[<</Subtype/Text/T({address})>>]>>endobj"));
    }

    [Theory, MemberData(nameof(Secrets))]
    public void Word_alan_kodundaki_sir_parcalara_bolunse_de_gosterilmez(string address)
    {
        NoSecret(Word($"<w:fldSimple w:instr=\"HYPERLINK &quot;{address}&quot;\"/>"));
        for (var cut = 1; cut < address.Length; cut++)
            NoSecret(Word($"<w:fldChar/><w:instrText> HYPERLINK \"{address[..cut]}</w:instrText><w:instrText>{address[cut..]}\" </w:instrText><w:fldChar/>"));
    }

    [Fact]
    public void Word_alan_kodunda_cift_cizgili_ag_yolundaki_parola_gosterilmez()
    {
        var row = Word("<w:fldSimple w:instr=\"INCLUDETEXT &quot;\\\\\\\\ali:Parola1@ornek-srv\\\\ortak\\\\a.docx&quot;\"/>");
        NoSecret(row);
        Assert.Equal(["ornek-srv"], row.Reals(LeakKind.Servers));
    }

    [Fact]
    public void Kapanmayan_alan_kodu_sinirda_durur()
    {
        var piece = "<w:instrText>" + new string('a', 1000) + "</w:instrText>";
        var row = Word("<w:fldSimple w:instr=\"LINK C:\\Users\\a.ornek\\x.xlsx\"/><w:fldChar/>" + string.Concat(Enumerable.Repeat(piece, 100)));
        Assert.Equal(FileProblem.Limited, row.Problem);
        Assert.Equal(["a.ornek"], row.Reals(LeakKind.People)); // sınıra kadar bulunan kaybolmaz
    }

    [Fact]
    public void Sayfa_ici_yorum_ve_baglanti_sayisi_sinirlidir()
    {
        Assert.Equal(FileProblem.Limited, Pdf("2 0 obj<</Annots[", string.Concat(Enumerable.Repeat("<</Subtype/Text/T(a)>>", 6000)), string.Concat(Enumerable.Repeat("<</S/URI/URI(b)>>", 6000)), "]>>endobj").Problem);
        Assert.Equal(FileProblem.Limited, Pdf("2 0 obj<</S/URI/URI(", new string('a', 40_000), ")>>endobj").Problem);
        Assert.Equal(FileProblem.Limited, Pdf("2 0 obj", new string('[', 40), "<</Subtype/Text/T(a)>>", new string(']', 40), "endobj").Problem);
    }

    [Fact]
    public void Paketteki_ayni_adresler_bellegi_dolduramaz()
    {
        const int count = 5000;
        var head = string.Concat(Enumerable.Range(1, count).Select(i => $"{i} 0 "));
        var random = new Random(1);
        string Name() => new([.. Enumerable.Range(0, 31_000).Select(_ => (char)random.Next('a', 'z'))]);
        var pack = Deflate(Encoding.ASCII.GetBytes($"{head}[<</Subtype/Text/T({Name()})>><</S/URI/URI({Name()})>>]"));
        var file = Bytes(Head, $"9 0 obj<</Type/ObjStm/N {count}/First {head.Length}/Filter/FlateDecode/Length {pack.Length}>>stream\n", pack, "\nendstream endobj", End);
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var held = 0L;
        using var done = new ManualResetEventSlim();
        var watcher = new Thread(() => { while (!done.Wait(20)) held = Math.Max(held, GC.GetTotalMemory(forceFullCollection: true) - before); });
        watcher.Start();
        var row = Read("a.pdf", file);
        done.Set();
        watcher.Join();
        Assert.True(held < 100L << 20, $"{held >> 20} MB");
        Assert.Equal(FileProblem.Limited, row.Problem);
    }

    private static void StopsInTime(byte[] data)
    {
        var rules = new LeakRules(new AliasBook());
        var watch = Stopwatch.StartNew();
        DocScanner.ReadFile(new("Klasör", "a.pdf", DocType.Pdf, () => new MemoryStream(data)), rules, new ReadBudget(default, maxTime: TimeSpan.FromSeconds(1)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(4), $"{watch.Elapsed.TotalSeconds:0.0} sn");
        Assert.Equal(FileProblem.Limited, rules.Problem);
    }

    [Fact]
    public void Ayni_metne_basvuran_binlerce_baglanti_ve_yorum_durur()
    {
        var text = string.Concat(Enumerable.Repeat("a@b.c ", 5000));
        StopsInTime(Bytes(Head, "1 0 obj(", text, ")endobj 2 0 obj<</Annots[", string.Concat(Enumerable.Repeat("<</S/URI/URI 1 0 R>>", 9000)), "]>>endobj", End));
        StopsInTime(Bytes(Head, "1 0 obj(", text, ")endobj 2 0 obj<</Annots[", string.Concat(Enumerable.Repeat("<</Subtype/Text/T 1 0 R>>", 9000)), "]>>endobj", End));
    }

    [Fact]
    public void Sarilmis_JPEG_bombasi_acilmaz()
    {
        FileRow Image(string filter, byte[] data) => Pdf($"2 0 obj<</Subtype/Image/Filter[{filter}/DCTDecode]/Length {data.Length}>>stream\n", data, "\nendstream endobj");
        var zeros = new byte[80_000_000];
        Assert.Equal(FileProblem.Limited, Image("/FlateDecode", Deflate(zeros)).Problem);
        Array.Fill(zeros, (byte)'z');
        Assert.Equal(FileProblem.Limited, Image("/FlateDecode/ASCII85Decode", Deflate(zeros[..30_000_000])).Problem);
        Assert.Equal(FileProblem.Limited, Image("/ASCII85Decode", zeros[..20_000_000]).Problem);
    }
}
