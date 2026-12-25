using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

public class PdfTests
{
    private const string End = "startxref\n0\n%%EOF\n";

    [Fact]
    public void Info_alanlari_okunur()
    {
        var row = Read("a.pdf", SampleFiles.Pdf("Ayşe Örnek", "Microsoft® Word 2010"));
        Assert.Null(row.Problem);
        Assert.Equal(["Ayşe Örnek"], row.Reals(LeakKind.People));
        Assert.Equal("Word 2010", Assert.Single(row.Traces, t => t.Kind == LeakKind.Software).Name.Alias);
        Assert.True(Read("a.pdf", SampleFiles.Pdf()).IsNoTrace);
    }

    [Fact]
    public void ObjStm_ve_XRef_akisi_icindeki_bilgi_okunur()
    {
        // 5 numaralı nesne sıkıştırılmış bölümde, yazarı ayrı nesnede (6).
        const string first = "<</Author 6 0 R/Title(C:\\\\Users\\\\a.ornek\\\\liste.docx)>>", second = "(Can Deneme)";
        var head = $"5 0 6 {first.Length + 1} ";
        var pack = Deflate(Encoding.Latin1.GetBytes(head + first + " " + second));
        var row = Read("a.pdf", Bytes("%PDF-1.7\n1 0 obj<</Type/Catalog>>endobj\n", $"2 0 obj\n<</Type/ObjStm/N 2/First {head.Length}/Filter/FlateDecode/Length {pack.Length}>>\nstream\r\n", pack, "\nendstream\nendobj\n",
            "3 0 obj\n<</Type/XRef/Info 5 0 R/Length 4>>stream\nabcd\nendstream\nendobj\n", End));
        Assert.Null(row.Problem);
        Assert.Equal(["a.ornek", "Can Deneme"], row.Reals(LeakKind.People).Order());
    }

    [Fact]
    public void Sikistirilmis_XMP_ve_yorum_yazari_okunur()
    {
        var xmp = Deflate(Encoding.UTF8.GetBytes("<?xpacket begin='\uFEFF'?><x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description xmlns:dc='http://purl.org/dc/elements/1.1/' xmlns:pdf='http://ns.adobe.com/pdf/1.3/' pdf:Producer='Örnek Yazıcı'><dc:creator><rdf:Seq><rdf:li>Ece Misal</rdf:li></rdf:Seq></dc:creator></rdf:Description></rdf:RDF></x:xmpmeta>"));
        var row = Read("a.pdf", Bytes("%PDF-1.7\n1 0 obj<</Type/Metadata/Subtype/XML/Filter[/FlateDecode]>>stream\n", xmp, "\nendstream\nendobj\n",
            "2 0 obj<</Type/Annot/Subtype/Highlight/T(Can Deneme)>>endobj\n3 0 obj<</Type/Annot/Subtype/Widget/T(alan1)>>endobj\ntrailer<</Root 1 0 R>>\n", End));
        Assert.Null(row.Problem);
        Assert.Equal(["Can Deneme", "Ece Misal"], row.Reals(LeakKind.People).Order());
        Assert.Equal(["Örnek Yazıcı"], row.Reals(LeakKind.Software));
    }

    [Fact]
    public void Uzerine_yazilmis_eski_yazar_da_bulunur()
    {
        var old = Encoding.Latin1.GetString(SampleFiles.Pdf("Eski Yazar"));
        var row = Read("a.pdf", Encoding.Latin1.GetBytes(old + "3 0 obj<</Author(Yeni Yazar)>>endobj\ntrailer<</Info 3 0 R/Prev 1>>\n" + End));
        Assert.Equal(["Eski Yazar", "Yeni Yazar"], row.Reals(LeakKind.People).Order());
    }

    [Fact]
    public void Ic_icelik_ve_acilan_boyut_sinirlidir()
    {
        Assert.Equal(FileProblem.Limited, Read("a.pdf", SampleFiles.Pdf(extra: "4 0 obj\n" + new string('[', 100_000) + "\nendobj\n")).Problem);
        var bomb = Deflate(new byte[80 << 20]);
        var row = Read("a.pdf", Bytes("%PDF-1.7\n1 0 obj<</Type/Metadata/Subtype/XML/Filter/FlateDecode>>stream\n", bomb, "\nendstream\nendobj\n2 0 obj<</Author(Can Deneme)>>endobj\ntrailer<</Info 2 0 R>>\n", End));
        Assert.Equal(FileProblem.Limited, row.Problem);
        Assert.Equal(["Can Deneme"], row.Reals(LeakKind.People));
    }

    [Theory]
    [InlineData("1 0 obj<</Type/Metadata/Filter/LZWDecode>>stream\nx\nendstream endobj trailer<<>>")] // tanınmayan sıkıştırma
    [InlineData("1 0 obj<</Type/Catalog>>endobj")] // dizin yok
    [InlineData("1 0 obj<</Type/Catalog>>endobj trailer<</Info 9 0 R>>")] // bilgi nesnesi kayıp
    [InlineData("1 0 obj<</Type/EmbeddedFile>>stream\nx\nendstream endobj trailer<<>>")] // ek dosya
    public void Okunamayan_bolum_varsa_eksik_okundu_denir(string body) =>
        Assert.Equal("Eksik okundu", Read("a.pdf", Bytes("%PDF-1.7\n", body, "\n", End)).Problem?.Short);
}
