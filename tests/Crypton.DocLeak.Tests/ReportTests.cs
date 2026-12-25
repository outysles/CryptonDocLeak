using System.Text.RegularExpressions;
using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

public class ReportTests
{
    private static readonly string[] Secrets = ["Ayşe", "Can Deneme", "Ece", "a.ornek", "c.deneme", "ornek.example", "ornek-dosya01", "ornek.lan", "Teklifler", "ornek-0", "gosterilmez", "eski fiyat", "Kamera", @"C:\"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ekranda_adlar_acik_olsa_bile_rapora_gercek_deger_girmez(bool shown)
    {
        var result = DemoScanner.Result();
        foreach (var f in result.Files)
        {
            f.Name.Show = f.Folder.Show = shown;
            foreach (var t in f.Traces) t.Name.Show = shown;
        }
        if (shown) Assert.Contains(result.Files, f => f.Traces.Any(t => t.Name.Display == "Ayşe Örnek"));
        foreach (var report in new[] { ReportWriter.ToHtml(result), ReportWriter.ToCsv(result) })
        {
            foreach (var secret in Secrets) Assert.DoesNotContain(secret, report);
            Assert.Contains("Kişi 1", report);
            Assert.Contains("Örnek veri", report);
        }
    }

    [Fact]
    public void Her_dosya_raporda_gecer_ve_okunamayan_temiz_denmez()
    {
        var result = DemoScanner.Result() with { SkippedNote = "2 klasör bağlantısına girmedik." };
        string html = ReportWriter.ToHtml(result), csv = ReportWriter.ToCsv(result);
        foreach (var f in result.Files)
        {
            Assert.Matches(Regex.Escape(f.Name.Alias) + @"\b", html);
            Assert.Contains($"\"{f.Name.Alias}\"", csv);
        }
        Assert.Contains("Buluttan inmemiş, bakılmadı", html);
        Assert.Contains("2 klasör bağlantısına girmedik.", html);
        Assert.Contains("2 klasör bağlantısına girmedik.", csv);
        Assert.Contains("default-src 'none'", html);
        Assert.DoesNotContain("http://", html);
        Assert.DoesNotContain("<script", html);
    }

    [Theory]
    [InlineData("=1+1", "\"'=1+1\"")]
    [InlineData("+a", "\"'+a\"")]
    [InlineData("@SUM(A1)", "\"'@SUM(A1)\"")]
    [InlineData(" -2", "\"' -2\"")]
    [InlineData("a;=cmd", "\"a;'=cmd\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    [InlineData("\t=1", "\"'\t=1\"")]
    [InlineData("Kişi 1", "\"Kişi 1\"")]
    public void CSV_hucresi_formul_baslatamaz(string value, string expected) => Assert.Equal(expected, ReportWriter.CsvCell(value));

    [Fact]
    public void Dosyaya_yazilan_rapor_BOM_ile_baslar()
    {
        var path = Path.GetTempFileName();
        try
        {
            ReportWriter.Write(DemoScanner.Result(), ReportFormat.Csv, path);
            Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(path)[..3]);
        }
        finally { File.Delete(path); }
    }
}
