using System.Diagnostics;
using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

public sealed class WalkerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("docleak-test-").FullName;
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Put(string relative, byte[] data)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }

    private ScanRequest Request(string? folder = null, bool subfolders = true) => new(folder ?? _root, AllTypes, subfolders);

    private static void Link(string link, string target)
    {
        if (!OperatingSystem.IsWindows()) { Directory.CreateSymbolicLink(link, target); return; }
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    private sealed class Progress(Action<ScanProgress> action) : IProgress<ScanProgress> { public void Report(ScanProgress value) => action(value); }

    [Fact]
    public async Task Gercek_klasor_taranir_dosyalar_degismez()
    {
        var doc = Put("a/teklif.docx", SampleFiles.Word(new() { Author = "Ayşe Örnek" }));
        Put("b/eski.doc", [1]);
        Put("b/~$eklif.docx", [1]);
        Put("b/not.txt", [1]);
        var (bytes, written) = (File.ReadAllBytes(doc), File.GetLastWriteTimeUtc(doc));
        var seen = new List<ScanProgress>();
        var result = await new DocScanner().ScanAsync(Request(), new Progress(seen.Add), default);
        Assert.Equal((3, 1, 2), (result.Files.Count, result.Files.Count(f => f.HasTraces), result.Files.Count(f => f.IsIncomplete)));
        Assert.Null(result.SkippedNote);
        Assert.Equal(bytes, File.ReadAllBytes(doc));
        Assert.Equal(written, File.GetLastWriteTimeUtc(doc));
        Assert.All(seen, p => Assert.Matches(@"^Dosya \d+ \([A-Z]+\)$", p.Current));
        Assert.Contains(result.Files, f => f.Problem == FileProblem.OfficeTemp);
    }

    [Fact]
    public async Task Klasor_baglantisi_izlenmez_ama_soylenir()
    {
        var outside = Directory.CreateTempSubdirectory("docleak-dis-").FullName;
        var link = Path.Combine(_root, "baglanti");
        try
        {
            File.WriteAllBytes(Path.Combine(outside, "gizli.docx"), SampleFiles.Word(new() { Author = "X" }));
            Link(link, outside);
            var result = await new DocScanner().ScanAsync(Request(), new Progress(_ => { }), default);
            Assert.Empty(result.Files);
            Assert.Equal("1 klasör bağlantısına girmedik.", result.SkippedNote);
            await Assert.ThrowsAsync<LinkedFolderException>(() => new DocScanner().ScanAsync(Request(link), new Progress(_ => { }), default));
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link);
            Directory.Delete(outside, true);
        }
    }

    [Fact]
    public void Dosya_baglantisi_acilmaz()
    {
        // Windows'ta simgesel bağlantı oluşturmak yönetici izni ya da geliştirici kipi ister; derleme makinesinde vardır.
        Put("alt/asil.txt", SampleFiles.Pdf("X"));
        File.CreateSymbolicLink(Path.Combine(_root, "a.pdf"), Path.Combine(_root, "alt", "asil.txt"));
        var file = FileWalker.Walk(Request(), default).Files.Single();
        Assert.Equal(FileProblem.Link, file.Skip);
        Assert.Throws<IOException>(() => file.Open());
    }

    [Theory]
    [InlineData(0x1000, true)] // OFFLINE
    [InlineData(0x40000, true)] // RECALL_ON_OPEN
    [InlineData(0x400000 | 0x20, true)] // RECALL_ON_DATA_ACCESS
    [InlineData(0x20 | 0x400, false)] // inmiş dosya
    public void Bulut_oznitelikleri_taninir(int attributes, bool expected) => Assert.Equal(expected, FileWalker.IsInCloud((FileAttributes)attributes));

    [Theory]
    [InlineData(0x9000001Au, true)] // bulut
    [InlineData(0x9000601Au, true)] // OneDrive
    [InlineData(0xA0000003u, false)] // klasör bağlantısı
    [InlineData(0xA000000Cu, false)] // simgesel bağlantı
    [InlineData(0u, false)]
    public void Yalnizca_bulut_isareti_baglanti_sayilmaz(uint tag, bool expected) => Assert.Equal(expected, FileWalker.IsOrdinaryTag(tag));

    [Fact]
    public async Task Cevrimdisi_dosya_acilmadan_atlanir()
    {
        if (!OperatingSystem.IsWindows()) return;
        var path = Put("a.pdf", SampleFiles.Pdf("X"));
        File.SetAttributes(path, FileAttributes.Offline);
        var file = FileWalker.Walk(Request(), default).Files.Single();
        Assert.Equal(FileProblem.CloudOnly, file.Skip);
        Assert.Throws<IOException>(() => file.Open());
        // Dosya kilitliyken de "açılamadı" değil "buluttan inmemiş" denir: hiç açılmaya çalışılmadı.
        using var hold = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        var row = Assert.Single((await new DocScanner().ScanAsync(Request(), new Progress(_ => { }), default)).Files);
        Assert.Equal(FileProblem.CloudOnly, row.Problem);
        Assert.Empty(row.Traces);
    }

    [Fact]
    public async Task Klasor_simgesel_baglantisi_da_izlenmez()
    {
        var outside = Directory.CreateTempSubdirectory("docleak-dis-").FullName;
        var link = Path.Combine(_root, "simgesel");
        try
        {
            File.WriteAllBytes(Path.Combine(outside, "gizli.pdf"), SampleFiles.Pdf("X"));
            Directory.CreateSymbolicLink(link, outside);
            var result = await new DocScanner().ScanAsync(Request(), new Progress(_ => { }), default);
            Assert.Empty(result.Files);
            Assert.Equal("1 klasör bağlantısına girmedik.", result.SkippedNote);
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link);
            Directory.Delete(outside, true);
        }
    }

    [Fact]
    public void Alt_klasor_ve_tur_secimi_ile_dosya_siniri_calisir()
    {
        Put("a.pdf", []);
        Put("b.jpg", []);
        Put("alt/c.pdf", []);
        Assert.Equal(2, FileWalker.Walk(Request(subfolders: false), default).Files.Count);
        Assert.Equal(2, FileWalker.Walk(Request() with { Types = new HashSet<DocType> { DocType.Pdf } }, default).Files.Count);
        var cut = FileWalker.Walk(Request(), default, maxFiles: 2);
        Assert.True(cut.IsTruncated);
        Assert.NotNull(DocScanner.Note(cut));
    }

    [Fact]
    public async Task Iptal_ve_eksik_klasor_hata_verir()
    {
        for (var i = 0; i < 5; i++) Put($"{i}.pdf", SampleFiles.Pdf());
        using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new DocScanner().ScanAsync(Request(), new Progress(_ => cancel.Cancel()), cancel.Token));
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => new DocScanner().ScanAsync(Request(Path.Combine(_root, "yok")), new Progress(_ => { }), default));
    }

    [Fact]
    public void Kilitli_dosya_okunamadi_sayilir()
    {
        var path = Put("a.pdf", SampleFiles.Pdf());
        using var hold = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var row = DocScanner.Read(FileWalker.Walk(Request(), default).Files, null, default).Single();
        Assert.Equal(FileProblem.NoAccess, row.Problem);
    }
}
