using System.Text;
using static Crypton.DocLeak.Core.SampleFiles;

namespace Crypton.DocLeak.Core;

/// <summary>--demo: uydurma şirketin bellekte üretilen dosyaları. Diske bakmaz; dosyalar gerçek okuyuculardan ve kurallardan geçer.</summary>
public sealed class DemoScanner : IDocScanner
{
    public static readonly ScanProgress Halfway = new(27, 42, "Dosya 28 (PDF)", 16, 2);

    public Task<ScanOutput> ScanAsync(ScanRequest request, IProgress<ScanProgress> progress, CancellationToken ct) =>
        Task.Run(() => Output(Files(), progress, ct, pauseMs: 25), ct);

    public static ScanOutput Result() => Output(Files(), null, default);

    /// <summary>Sekiz dosya: altısında iz yok, ikisine tam bakılamadı.</summary>
    public static ScanOutput ResultWithoutTraces()
    {
        var files = Files();
        return Output([.. new[] { 4, 6, 11, 13, 14, 19, 31, 40 }.Select(no => files[no - 1])], null, default);
    }

    private static ScanOutput Output(IReadOnlyList<FoundFile> files, IProgress<ScanProgress>? progress, CancellationToken ct, int pauseMs = 0) =>
        new(DocScanner.Read(files, progress, ct, pauseMs), DateTime.Now, IsDemo: true);

    private static IReadOnlyList<FoundFile> Files()
    {
        const string ayse = "Ayşe Örnek", can = "Can Deneme", ece = "Ece Misal", mail = "ayse@ornek.example", oldOffice = "14.0000",
            camera = "Örnek Kamera K1", producer = "Örnek PDF Yazıcı 2.1",
            path1 = @"C:\Users\a.ornek\Belgeler\Fiyat\", path2 = @"C:\Users\c.deneme\Masaüstü\Teklif\", server = @"file:///\\ornek-dosya01\satis\kurlar.xlsx";
        const string offers = "Teklifler", prices = "Fiyat listeleri", photos = "Fotoğraflar", site = "Web sitesi";

        var special = new Dictionary<int, FoundFile>();
        void Put(int no, string folder, DocType type, string extension, byte[] data, FileProblem? skip = null) =>
            special[no] = new(folder, $"ornek-{no:00}{extension}", type, () => new MemoryStream(data, writable: false), skip ?? FileWalker.OldFormat(extension));

        Put(1, offers, DocType.Word, ".docx", Word(new() { Author = ayse, Keywords = mail, Version = oldOffice }));
        Put(2, offers, DocType.Word, ".docx", Word(new() { Author = ayse, Keywords = mail }));
        Put(3, offers, DocType.Word, ".docx", Word(new() { Author = ayse, Commenter = can, HasDeletedText = true, Template = "https://sablon.ornek.lan/kurumsal.dotx?anahtar=gosterilmez" }));
        Put(5, offers, DocType.Word, ".docx", Word(new() { Author = can, HasDeletedText = true, Keywords = "satis@ornek.example" }));
        Put(7, prices, DocType.Excel, ".xlsx", Excel(new() { Author = ayse, SavedIn = path1, Link = server, Version = oldOffice }));
        Put(8, prices, DocType.Excel, ".xlsx", Excel(new() { Author = ayse, SavedIn = path1, Link = server }));
        Put(9, prices, DocType.PowerPoint, ".pptx", PowerPoint(new() { Author = ece, Commenter = ayse, Version = oldOffice }));
        Put(10, prices, DocType.Excel, ".xlsm", Excel(new() { Author = can, SavedIn = path2 }));
        Put(12, photos, DocType.Photo, ".jpg", Photo(camera, hasLocation: true));
        Put(15, photos, DocType.Photo, ".jpg", Photo(camera, hasLocation: true));
        Put(16, photos, DocType.Photo, ".jpg", Photo(hasLocation: true));
        Put(17, offers, DocType.Word, ".doc", []);
        Put(18, prices, DocType.Excel, ".xls", []);
        Put(21, prices, DocType.Pdf, ".pdf", Pdf(can, producer));
        Put(22, prices, DocType.Pdf, ".pdf", Pdf(ayse, producer));
        Put(23, prices, DocType.Pdf, ".pdf", Pdf(ayse));
        foreach (var no in new[] { 24, 25, 30 }) Put(no, site, DocType.Pdf, ".pdf", Pdf(null, producer));
        Put(31, site, DocType.Pdf, ".pdf", Encoding.Latin1.GetBytes("%PDF-1.7\n1 0 obj\n<</Type/Catalog>>\nendobj\ntrailer\n<</Root 1 0 R/Encrypt 9 0 R>>\nstartxref\n0\n%%EOF\n"));
        Put(35, site, DocType.Pdf, ".pdf", Pdf(extra: "4 0 obj\n" + new string('[', 100) + new string(']', 100) + "\nendobj\n"));
        Put(38, offers, DocType.PowerPoint, ".pptx", [], FileProblem.CloudOnly);
        Put(40, offers, DocType.Word, ".docx", "PK\u0003\u0004 yarım kalmış dosya"u8.ToArray());

        for (var no = 1; no <= 42; no++)
        {
            if (special.ContainsKey(no)) continue;
            if (no % 3 == 0) Put(no, offers, DocType.Word, ".docx", Word(new()));
            else Put(no, site, DocType.Pdf, ".pdf", Pdf());
        }
        return [.. special.OrderBy(f => f.Key).Select(f => f.Value)];
    }
}
