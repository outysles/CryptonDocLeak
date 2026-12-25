using System.IO.Compression;
using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

/// <summary>Bozuk, dev ya da kötü niyetli dosyalar. Hiçbiri "iz görülmedi" sayılmamalı.</summary>
public class HostileFileTests
{
    private static void Incomplete(FileRow row, FileProblem problem)
    {
        Assert.Equal(problem, row.Problem);
        Assert.False(row.IsNoTrace);
    }

    [Fact]
    public void Zip_bombasi_sinirda_durur_ama_ust_bilgi_yine_okunur()
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            using (var types = zip.CreateEntry("[Content_Types].xml").Open()) types.Write(Encoding.UTF8.GetBytes(Types));
            using (var body = zip.CreateEntry("word/document.xml").Open())
            {
                body.Write(Encoding.UTF8.GetBytes(Body[..^"</w:document>".Length]));
                var spaces = new byte[1 << 20];
                Array.Fill(spaces, (byte)' ');
                for (var i = 0; i < 300; i++) body.Write(spaces);
            }
            using var core = zip.CreateEntry("docProps/core.xml").Open();
            core.Write(Encoding.UTF8.GetBytes("<coreProperties><creator>Ayşe Örnek</creator></coreProperties>"));
        }
        Assert.True(memory.Length < 2 << 20);
        var before = GC.GetAllocatedBytesForCurrentThread(); // yan testler sayılmasın
        var row = Read("bomba.docx", memory.ToArray());
        Incomplete(row, FileProblem.Limited);
        Assert.Equal(["Ayşe Örnek"], row.Reals(LeakKind.People));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 100L << 20);
    }

    [Fact]
    public void Cok_sayida_girdi_sinirda_durur() =>
        Incomplete(Read("a.docx", Docx([.. Enumerable.Range(0, ReadBudget.MaxEntries).Select(i => ($"x{i}.xml", ""))])), FileProblem.Limited);

    [Fact]
    public void Ic_ice_belgeler_sinirda_durur()
    {
        var inner = SampleFiles.Word(new());
        for (var i = 0; i < 4; i++) inner = ZipBytes(("[Content_Types].xml", Encoding.UTF8.GetBytes(Types)), ("word/document.xml", Encoding.UTF8.GetBytes(Body)), ("word/embeddings/a.docx", inner));
        Incomplete(Read("a.docx", inner), FileProblem.Embedded);
    }

    [Fact]
    public void Sure_ve_toplam_bayt_siniri_calisir()
    {
        Assert.Throws<LimitException>(() => new ReadBudget(default, maxTime: TimeSpan.FromSeconds(-1)).Check());
        Assert.Throws<LimitException>(() => new ReadBudget(default, maxBytes: 10).Take(11));
        Assert.Throws<OperationCanceledException>(() => new ReadBudget(new CancellationToken(true)).Check());
    }

    [Theory]
    [InlineData("<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><coreProperties><creator>&x;</creator></coreProperties>")]
    [InlineData("<!DOCTYPE a SYSTEM \"http://127.0.0.1:9/a.dtd\"><coreProperties/>")]
    [InlineData("<!DOCTYPE a [<!ENTITY a \"aaaa\"><!ENTITY b \"&a;&a;&a;\">]><coreProperties><creator>&b;</creator></coreProperties>")]
    public void DTD_ve_dis_varlik_reddedilir(string core)
    {
        var row = Read("a.docx", Docx(("docProps/core.xml", core)));
        Incomplete(row, FileProblem.Partial);
        Assert.Empty(row.Traces);
        var pdf = SampleFiles.Pdf(extra: $"4 0 obj\n<</Type/Metadata/Subtype/XML/Length {core.Length}>>stream\n{core}\nendstream\nendobj\n");
        Incomplete(Read("a.pdf", pdf), FileProblem.Partial);
    }

    [Fact]
    public void Bozuk_ve_yarim_dosyalar_okunamadi_sayilir()
    {
        var good = SampleFiles.Word(new() { Author = "Ayşe Örnek" });
        Incomplete(Read("a.docx", good[..(good.Length / 2)]), FileProblem.Broken);
        Incomplete(Read("a.docx", []), FileProblem.Broken);
        Incomplete(Read("a.docx", Encoding.UTF8.GetBytes("düz yazı")), FileProblem.Broken);
        Incomplete(Read("a.docx", ZipBytes(("resim.txt", [1]))), FileProblem.Broken);
        Incomplete(Read("a.pdf", []), FileProblem.Broken);
        Incomplete(Read("a.jpg", [1, 2, 3]), FileProblem.Broken);
        Incomplete(Read("a.jpg", [0xFF, 0xD8, 0xFF, 0xE1, 0x40, 0x00, 1]), FileProblem.Partial);
        Assert.NotNull(Read("a.pdf", SampleFiles.Pdf("Ayşe Örnek")[..120]).Problem);
    }

    /// <summary>Rastgele bozulan bayt hiçbir zaman taramayı düşürmez.</summary>
    [Fact]
    public void Rastgele_bozulan_dosyalar_taramayi_durdurmaz()
    {
        var random = new Random(42);
        (string, byte[])[] samples = [("a.docx", SampleFiles.Word(new() { Author = "A", HasDeletedText = true })), ("a.pdf", SampleFiles.Pdf("A", "B")), ("a.jpg", SampleFiles.Photo("K", true))];
        foreach (var (name, data) in samples)
            for (var i = 0; i < 400; i++)
            {
                var copy = data.ToArray();
                for (var k = 0; k < 4; k++) copy[random.Next(copy.Length)] = (byte)random.Next(256);
                Assert.NotNull(Read(name, copy[..random.Next(copy.Length / 2, copy.Length)]));
            }
    }

    [Fact]
    public void Sifreli_dosyalar_okunamadi_sayilir()
    {
        Incomplete(Read("a.pdf", Encoding.Latin1.GetBytes("%PDF-1.7\n1 0 obj\n<</Author(Gizli Ad)>>\nendobj\ntrailer\n<</Info 1 0 R/Encrypt 5 0 R>>\nstartxref\n0\n%%EOF")), FileProblem.Encrypted);
        byte[] ole = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        Incomplete(Read("a.docx", [.. ole, .. new byte[70_000], .. Encoding.Unicode.GetBytes("EncryptedPackage"), .. new byte[100]]), FileProblem.Encrypted);
        var renamed = Read("a.docx", [.. ole, .. new byte[4096]]);
        Assert.Equal("Okunamadı", renamed.Problem?.Short);
        Assert.StartsWith("Eski dosya biçimi", renamed.Problem?.Title);
    }

    [Theory]
    [InlineData("a.doc")]
    [InlineData("a.xls")]
    [InlineData("a.ppt")]
    public void Eski_bicim_okunamadi_sayilir(string name)
    {
        var row = Read(name, [0xD0, 0xCF, 0x11, 0xE0]);
        Assert.Equal(("Okunamadı", false), (row.Problem?.Short, row.IsNoTrace));
    }

    [Fact]
    public void Cok_yazarli_dosyada_iz_sayisi_sinirlidir()
    {
        var comments = string.Concat(Enumerable.Range(0, 5000).Select(i => $"<w:comment w:author=\"Kişi {i}\"/>"));
        var row = Read("a.docx", Docx(("word/comments.xml", $"<w:comments xmlns:w=\"w\">{comments}</w:comments>")));
        Incomplete(row, FileProblem.Limited);
        Assert.InRange(row.Traces.Count, 1, 100);
    }

    [Fact]
    public void Cekirdekte_ag_kodu_yoktur() =>
        Assert.DoesNotContain(typeof(DocScanner).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("System.Net") || a.Name.Contains("Process"));
}
