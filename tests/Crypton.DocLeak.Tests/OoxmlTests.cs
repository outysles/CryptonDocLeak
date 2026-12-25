using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

public class OoxmlTests
{
    [Fact]
    public void Excelde_yazar_kullanici_yol_sunucu_ve_eski_surum_bulunur()
    {
        var row = Read("a.xlsx", SampleFiles.Excel(new() { Author = "Ayşe Örnek", SavedIn = @"C:\Users\a.ornek\Fiyat\", Link = @"file:///\\ornek-dosya01\satis\kur.xlsx", Version = "14.0300" }));
        Assert.Null(row.Problem);
        Assert.Equal(["a.ornek", "Ayşe Örnek"], row.Reals(LeakKind.People).Order());
        Assert.Contains(@"C:\Users\a.ornek\Fiyat", row.Reals(LeakKind.Paths));
        Assert.Equal(["ornek-dosya01"], row.Reals(LeakKind.Servers));
        Assert.Equal("Office 2010", Assert.Single(row.Traces, t => t.Kind == LeakKind.Software).Name.Alias);
        Assert.Equal("Yazar, son kaydeden", Assert.Single(row.Traces, t => t.Name.Alias == "Kişi 1").What);
        Assert.Equal(Tone.High, row.Tone);
    }

    [Theory]
    [InlineData("16.0300")]
    [InlineData("3.1")]
    [InlineData("")]
    public void Office_16_ya_da_bilinmeyen_surum_eski_sayilmaz(string version) =>
        Assert.True(Read("a.docx", SampleFiles.Word(new() { Version = version })).IsNoTrace);

    [Fact]
    public void LibreOffice_surum_numarasi_Office_2013_sanilmaz()
    {
        var row = Read("a.docx", Docx(("docProps/app.xml", "<Properties><Application>LibreOffice/7.4</Application><AppVersion>15.0000</AppVersion></Properties>")));
        Assert.Equal("LibreOffice/7.4", Assert.Single(row.Traces).Real());
        Assert.Equal(Tone.Low, row.Tone);
    }

    [Fact]
    public void Yorum_ve_degisiklik_yazarlari_bulunur_silinen_metin_modele_girmez()
    {
        var row = Read("a.docx", SampleFiles.Word(new() { Author = "Can Deneme", Commenter = "Ece Misal", HasDeletedText = true }));
        Assert.Equal(["Can Deneme", "Ece Misal"], row.Reals(LeakKind.People).Order());
        var deleted = Assert.Single(row.Traces, t => t.Kind == LeakKind.DeletedText);
        Assert.Equal("Silinmiş görünen metin var", deleted.Real());
        Assert.DoesNotContain("eski fiyat", string.Join('|', row.Traces.Select(t => t.Real() + t.What + t.Where)));
    }

    [Fact]
    public void Excel_ve_PowerPoint_yorum_yazarlari_bulunur()
    {
        var excel = Read("a.xlsx", SampleFiles.Zip(("[Content_Types].xml", Types), ("xl/workbook.xml", "<workbook/>"),
            ("xl/comments1.xml", "<comments><authors><author>Ayşe Örnek</author></authors><commentList><comment authorId=\"0\"><text><t>gizli not</t></text></comment></commentList></comments>"),
            ("xl/persons/person.xml", "<personList><person displayName=\"Can Deneme\" userId=\"S::can@ornek.example::1\"/></personList>")));
        Assert.Equal(["Ayşe Örnek", "Can Deneme"], excel.Reals(LeakKind.People).Order());
        Assert.Equal(["can@ornek.example"], excel.Reals(LeakKind.Emails));
        Assert.Equal(["Ece Misal"], Read("a.pptx", SampleFiles.PowerPoint(new() { Commenter = "Ece Misal" })).Reals(LeakKind.People));
    }

    [Fact]
    public void Dosyanin_icindeki_fotografta_ve_gomulu_belgede_de_iz_aranir()
    {
        var row = Read("a.docx", ZipBytes(("[Content_Types].xml", Encoding.UTF8.GetBytes(Types)), ("word/document.xml", Encoding.UTF8.GetBytes(Body)),
            ("word/media/image1.jpeg", SampleFiles.Photo(hasLocation: true)), ("word/embeddings/tablo.xlsx", SampleFiles.Excel(new() { Author = "Ece Misal" }))));
        Assert.Null(row.Problem);
        Assert.Contains(row.Traces, t => t.Kind == LeakKind.Location);
        Assert.Equal(["Ece Misal"], row.Reals(LeakKind.People));
    }

    [Theory]
    [InlineData("word/vbaProject.bin")]
    [InlineData("word/embeddings/oleObject1.bin")]
    [InlineData("word/bilinmeyen.xyz")]
    public void Bakilamayan_parca_varsa_dosya_eksik_okunur(string part)
    {
        var row = Read("a.docx", Docx((part, "x")));
        Assert.Equal("Eksik okundu", row.Problem?.Short);
        Assert.False(row.IsNoTrace);
    }

    [Fact]
    public void Veri_baglantisinda_parola_hicbir_yere_girmez()
    {
        var row = Read("a.xlsx", SampleFiles.Zip(("[Content_Types].xml", Types), ("xl/workbook.xml", "<workbook/>"),
            ("xl/connections.xml", "<connections><connection><dbPr connection=\"Provider=X;Data Source=ornek-sql01\\ANA;User ID=rapor;Password=gizli@parola.example\"/></connection></connections>")));
        Assert.Equal(["ornek-sql01"], row.Reals(LeakKind.Servers));
        Assert.Equal(["rapor"], row.Reals(LeakKind.People));
        Assert.DoesNotContain("gizli", string.Join('|', row.Traces.Select(t => t.Real())));
    }
}
