using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

/// <summary>Bakılmadığı hâlde "iz görülmedi" denen dosyalar: her biri denetimde bulunmuş bir hatadır.</summary>
public class CoverageTests
{
    private const string End = "startxref\n0\n%%EOF\n";

    private static FileRow Pdf(params object[] body) => Read("a.pdf", Bytes(["%PDF-1.7\n1 0 obj<</Type/Catalog>>endobj\n", .. body, "\ntrailer<</Root 1 0 R>>\n", End]));

    private static FileRow Excel(params (string Name, byte[] Data)[] parts) =>
        Read("a.xlsx", ZipBytes([("[Content_Types].xml", Encoding.UTF8.GetBytes(Types)), ("xl/workbook.xml", "<workbook/>"u8.ToArray()), .. parts]));

    [Fact]
    public void Sayfanin_icine_yazilmis_PDF_yorumu_ve_baglantisi_bulunur()
    {
        var row = Pdf("2 0 obj<</Type/Page/Annots[<</Subtype/Text/T(Can Deneme)>><</Subtype/Link/A<</S/URI/URI(file:///C:/Users/a.ornek/x.docx)>>>>",
            "<</Subtype/Link/A<</S/GoToR/F(\\\\\\\\ornek-srv\\\\ortak\\\\y.pdf)>>>><</A<</S/URI/URI(https://www.ornek.example/)>>>>]>>endobj");
        Assert.Null(row.Problem);
        Assert.Equal(["a.ornek", "Can Deneme"], row.Reals(LeakKind.People).Order());
        Assert.Equal(["ornek-srv"], row.Reals(LeakKind.Servers));
        Assert.Equal(["Ece Misal"], Pdf("3 0 obj[<</Subtype/Highlight/T(Ece Misal)>>]endobj").Reals(LeakKind.People));
    }

    [Fact]
    public void Turu_yazilmamis_PDF_eki_eksik_okundu_sayilir() =>
        Assert.Equal(FileProblem.Embedded, Pdf("2 0 obj<</Length 1>>stream\nx\nendstream endobj 3 0 obj<</Type/Filespec/F(a.txt)/EF<</F 2 0 R>>>>endobj").Problem);

    [Fact]
    public void Yarida_kesilmis_web_PDF_i_eksik_okundu_sayilir()
    {
        var head = "%PDF-1.7\n1 0 obj<</Linearized 1>>endobj\ntrailer<</Root 2 0 R>>\n" + End + "2 0 obj<</Type/Catalog>>endobj\n";
        Assert.Equal(FileProblem.Partial, Read("a.pdf", Bytes(head)).Problem);
        Assert.Null(Read("a.pdf", Bytes(head, "trailer<<>>\n", End)).Problem);
    }

    [Fact]
    public void Sikistirilmis_PDF_fotografi_acilir_acilamazsa_soylenir()
    {
        var photo = SampleFiles.Photo(hasLocation: true);
        FileRow Image(string filter, byte[] data) => Pdf($"2 0 obj<</Subtype/Image/Filter{filter}/Length {data.Length}>>stream\n", data, "\nendstream endobj");
        foreach (var row in new[] { Image("/DCTDecode", photo), Image("[/FlateDecode/DCTDecode]", Deflate(photo)), Image("[/ASCII85Decode/DCTDecode]", Encoding.ASCII.GetBytes(Ascii85(photo))) })
        {
            Assert.Null(row.Problem);
            Assert.Single(row.Traces, t => t.Kind == LeakKind.Location);
        }
        Assert.Equal(FileProblem.Partial, Image("[/LZWDecode/DCTDecode]", photo).Problem);
        Assert.Equal(FileProblem.Partial, Image(" 9 0 R", photo).Problem);
        Assert.Equal(FileProblem.Partial, Image("[/ASCII85Decode/DCTDecode]", "\x7F"u8.ToArray()).Problem);
    }

    private static string Ascii85(byte[] data)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < data.Length; i += 4)
        {
            var size = Math.Min(4, data.Length - i);
            uint v = 0;
            for (var k = 0; k < 4; k++) v = v << 8 | (k < size ? data[i + k] : 0u);
            if (v == 0 && size == 4) { sb.Append('z'); continue; }
            var group = new char[5];
            for (var k = 4; k >= 0; k--, v /= 85) group[k] = (char)('!' + v % 85);
            sb.Append(group, 0, size + 1);
        }
        return sb.Append("~>").ToString();
    }

    [Fact]
    public void PDF_bilgi_nesnesi_okunamazsa_ya_da_eski_degeri_kaldiysa_bilinir()
    {
        Assert.Equal(FileProblem.Partial, Read("a.pdf", Bytes("%PDF-1.7\n1 0 obj 5 endobj trailer<</Info 1 0 R>>\n", End)).Problem);
        Assert.Equal(["Eski Yazar", "Yeni Yazar"], Read("a.pdf", Bytes("%PDF-1.7\n1 0 obj<</Author 2 0 R>>endobj 2 0 obj(Eski Yazar)endobj trailer<</Info 1 0 R>>\n", End,
            "2 0 obj(Yeni Yazar)endobj trailer<</Info 1 0 R>>\n", End)).Reals(LeakKind.People).Order());
    }

    [Fact]
    public void Ozet_tabloyu_yenileyen_kisi_bulunur() =>
        Assert.Equal(["Ece Misal"], Excel(("xl/pivotCache/pivotCacheDefinition1.xml", Encoding.UTF8.GetBytes("<pivotCacheDefinition refreshedBy=\"Ece Misal\"/>"))).Reals(LeakKind.People));

    [Fact]
    public void Uzantisi_png_olan_JPEG_de_okunur()
    {
        Assert.Contains(Excel(("xl/media/image1.png", SampleFiles.Photo(hasLocation: true))).Traces, t => t.Kind == LeakKind.Location);
        Assert.True(Excel(("xl/media/image1.png", [0x89, 0x50, 0x4E, 0x47])).IsNoTrace);
    }

    [Theory]
    [InlineData("customXml/item1.xml", "<DataMashup xmlns=\"http://schemas.microsoft.com/DataMashup\">AAAA</DataMashup>")]
    [InlineData("xl/printerSettings/printerSettings1.bin", "<?xml version=\"1.0\"?><plist/>")]
    public void Icine_bakilamayan_Excel_parcasi_eksik_okundu_sayilir(string name, string text) =>
        Assert.Equal(FileProblem.Partial, Excel((name, Encoding.UTF8.GetBytes(text))).Problem);

    [Fact]
    public void Ozel_parca_belgenin_ana_parcasi_sayilmaz() =>
        Assert.Equal(FileProblem.Partial, Read("a.docx", SampleFiles.Zip(("[Content_Types].xml", Types), ("customXml/item1.xml", "<document/>"))).Problem);

    [Fact]
    public void Word_alan_kodundaki_bolunmus_yol_bulunur()
    {
        const string field = "<w:ftr xmlns:w=\"w\"><w:fldChar/><w:instrText> LINK Excel.Sheet.12 \"C:\\\\Users\\\\</w:instrText><w:instrText>a.ornek\\\\x.xlsx\" </w:instrText><w:fldChar/>" +
            "<w:fldSimple w:instr=\"INCLUDEPICTURE &quot;\\\\\\\\ornek-srv\\\\ortak\\\\a.png&quot;\"/></w:ftr>";
        var row = Read("a.docx", Docx(("word/footer1.xml", field)));
        Assert.Equal(["a.ornek"], row.Reals(LeakKind.People));
        Assert.Equal(["ornek-srv"], row.Reals(LeakKind.Servers));
    }

    [Theory]
    [InlineData("Normal.dotm", 0)]
    [InlineData("NormalEmail.dotm", 0)]
    [InlineData("Normal-OrnekKurum.dotx", 1)]
    [InlineData(@"\\ornek-srv\sablon\Normal.dotm", 2)]
    public void Yalnizca_bos_sablon_atlanir(string template, int count) =>
        Assert.Equal(count, Read("a.docx", Docx(("docProps/app.xml", $"<Properties><Template>{template}</Template></Properties>"))).Traces.Count);
}
