using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

public class RulesTests
{
    private static LeakRules New() => new(new AliasBook());
    private static string[] Reals(LeakRules rules) => [.. rules.Traces.Select(t => t.Real()).Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData("https://ali:Parola1@sablon.ornek.lan/a.dotx?sig=JETON#t=JETON", "sablon.ornek.lan")]
    [InlineData("https://dosya.ornek.example/a.dotx?token=JETON", "dosya.ornek.example")]
    [InlineData(@"\\ali:Parola1@ornek-srv\ortak\a.dotx?x=JETON", @"\\ornek-srv\ortak\a.dotx|ornek-srv")]
    [InlineData("file://ali:Parola1@ornek-srv/ortak/a.dotx", @"\\ornek-srv\ortak\a.dotx|ornek-srv")]
    [InlineData(@"\\ornek-srv@SSL\DavWWWRoot\a", @"\\ornek-srv\DavWWWRoot\a|ornek-srv")]
    [InlineData("file:///C:/Users/a.ornek/Bel%20geler/a.dotx", @"C:\Users\a.ornek\Bel geler\a.dotx|a.ornek")]
    [InlineData(@"\\?\UNC\ornek-srv\ortak", @"\\ornek-srv\ortak|ornek-srv")]
    [InlineData("http://ali:p/w@x y", "Çözülemeyen adres")]
    [InlineData("https://ornek-my.sharepoint.com/personal/a_ornek_example/Documents/x.xlsx?e=JETON", "a_ornek_example|ornek-my.sharepoint.com")]
    public void Adresten_yalnizca_sunucu_ve_yol_kalir(string address, string expected)
    {
        var rules = New();
        rules.Address(address, "x");
        Assert.Equal(expected.Split('|').Order(StringComparer.Ordinal), Reals(rules));
        Assert.DoesNotContain(Reals(rules), r => r.Contains("Parola1") || r.Contains("JETON"));
    }

    [Theory]
    [InlineData("https://www.ornek.example/kampanya")]
    [InlineData("#Sayfa1")]
    [InlineData("tel:0000")]
    public void Siradan_kopru_iz_sayilmaz(string link)
    {
        var rules = New();
        rules.Address(link, "Köprü", isLink: true);
        Assert.Empty(rules.Traces);
    }

    [Fact]
    public void Serbest_metinde_eposta_yol_ve_ic_adres_bulunur()
    {
        var rules = New();
        rules.Text(@"ayse@ornek.example, C:\Users\a.ornek\x; intranet.ornek.local parola=Cok@gizli.example https://u:p@h.lan/?q=1", "x");
        Assert.Equal([@"C:\Users\a.ornek\x", "a.ornek", "ayse@ornek.example", "h.lan", "intranet.ornek.local"], Reals(rules));
    }

    [Theory]
    [InlineData(@"C:\Users\Public\x", null)]
    [InlineData("/Users/ece/Desktop/x", "ece")]
    [InlineData(@"D:\Documents and Settings\can\x", "can")]
    public void Klasor_yolundan_kullanici_adi_ayrilir(string path, string? user)
    {
        var rules = New();
        rules.Text(path, "x");
        Assert.Equal(user, rules.Traces.SingleOrDefault(t => t.Kind == LeakKind.People)?.Real());
    }

    [Theory]
    [InlineData("Yazar")]
    [InlineData("Microsoft Office User")]
    [InlineData("  ")]
    public void Bos_ya_da_genel_ad_kisi_sayilmaz(string name)
    {
        var rules = New();
        rules.Person(name, "Yazar", "x");
        Assert.Empty(rules.Traces);
    }

    [Fact]
    public void Ayni_deger_butun_dosyalarda_ayni_nesnedir()
    {
        var rows = Read([("a.docx", SampleFiles.Word(new() { Author = "Ayşe Örnek" })), ("b.pdf", SampleFiles.Pdf(" ayşe  örnek ")), ("c.pdf", SampleFiles.Pdf("Can Deneme"))]);
        var names = rows.OrderBy(r => r.Name.Alias).Select(r => r.Traces.Single().Name).ToList();
        Assert.Same(names[0], names[1]);
        Assert.Equal("Kişi 2", names[2].Alias);
        Assert.Same(rows[0].Folder, rows[1].Folder);
        var group = Assert.Single(Grouping.From(rows));
        Assert.Equal([2, 1], group.TopValues.Select(v => v.FileCount));
    }

    [Fact]
    public void Yazi_yonunu_ceviren_ve_gorunmez_karakterler_atilir() => Assert.Equal("gpj.exe", LeakRules.Clean("\u202Egpj\u200B.exe\0"));
}
