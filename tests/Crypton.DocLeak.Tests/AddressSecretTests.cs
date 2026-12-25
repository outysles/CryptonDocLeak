using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

/// <summary>Bulgu: tuhaf yazılmış adresteki parola ya da jeton, adlar açılınca ekrana çıkıyordu.</summary>
public class AddressSecretTests
{
    private static string[] Reals(Action<LeakRules> read)
    {
        var rules = new LeakRules(new AliasBook());
        read(rules);
        return [.. rules.Traces.Select(t => t.Real())];
    }

    private static void NoSecret(string[] reals)
    {
        foreach (var secret in new[] { "Parola", "ola1", "JETON" })
            Assert.DoesNotContain(reals, r => r.Contains(secret, StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(reals); // sır atılır ama iz sessizce kaybolmaz
    }

    [Theory]
    [InlineData("//ali:Parola1@ornek-srv/ortak/a.dotx")]
    [InlineData("//JETON@ornek-srv/ortak/a.dotx")]
    [InlineData(@"\/ali:Parola1@ornek-srv/ortak/a.dotx")]
    [InlineData("%5C%5Cali:Parola1@ornek-srv%5Cortak")]
    [InlineData("%2F%2Fali%3AParola1%40ornek-srv/ortak")]
    [InlineData("şule:Parola1@ornek-srv/ortak/a.dotx")]
    [InlineData("a:Parola1@ornek-srv/ortak/a.dotx")]
    [InlineData("JETON@ornek-srv/ortak/a.dotx")]
    [InlineData("file:///ali:Parola1@ornek-srv/ortak/a.dotx")]
    [InlineData("file://a:Parola1@ornek-srv/ortak/a.dotx")]
    [InlineData("file:ali:Parola1@ornek-srv/ortak/a.dotx")]
    [InlineData("file://ali%253AParola1%2540ornek-srv/ortak/a.dotx")]
    [InlineData("file:///C:/x/a.dotx%3Fsig=JETON")]
    [InlineData("file:///C:/x/a.dotx%253Fsig%253DJETON")]
    [InlineData("file:///C:/x/a.dotx#JETON")]
    [InlineData("file:///C:/x/a.dotx;access_token=JETON")]
    [InlineData(@"C:\x\a.dotx#x=JETON")]
    [InlineData(@"\\ornek-srv\x\a.dotx#JETON")]
    [InlineData("a.dotx#access_token=JETON")]
    [InlineData("a.dotx%3Fx=JETON")]
    [InlineData("\\\\ali\uFF1AParola1\uFF20ornek-srv\\ortak")]
    [InlineData("https://ali\uFF1AParola1\uFF20ornek.lan/ortak")]
    [InlineData("https://ali%3AParola1%40ornek.lan/ortak")]
    [InlineData("https://ali:Par/ola1@ornek.lan/ortak")]
    [InlineData("https:/ali:Parola1@ornek.lan/ortak")]
    [InlineData("https://ornek-my.sharepoint.com/personal/a_ornek%3Fx=JETON")]
    [InlineData(@"\\ali:Parola1@ornek-srv@SSL\ortak")]
    [InlineData("mailto:ali:Parola1@ornek.example")]
    [InlineData(":Parola1@ornek-srv")]
    [InlineData("mailto:ali%3AParola1@ornek.example")]
    public void Baglanti_adresindeki_sir_gosterilmez(string address) => NoSecret(Reals(r => r.Address(address, "x")));

    [Theory]
    [InlineData(@"\\ali:Parola1@srv.ornek.lan\ortak\a.dotx")]
    [InlineData("//ali:Parola1@srv.ornek.lan/ortak")]
    [InlineData("ali:Parola1@srv.ornek.lan")]
    [InlineData("mailto:ali:Parola1@srv.ornek.lan")]
    [InlineData("http:/ali%3AParola1@srv.ornek.lan/x")]
    [InlineData("sip:ali:Parola1?%2540srv.ornek.lan")]
    [InlineData("//ali:\"Parola1@srv.ornek.lan/ortak")]
    [InlineData("https://ali:Par ola1@srv.ornek.lan/ortak")]
    [InlineData("https://ali:Par\"ola1@srv.ornek.lan/ortak")]
    [InlineData("https://ali:Parola1@srv.ornek.lan/ortak?x=JETON")]
    [InlineData(@"C:\x\a.dotx#x=JETON")]
    public void Serbest_metindeki_adresin_parolasi_eposta_sanilmaz(string text)
    {
        NoSecret(Reals(r => r.Text(text, "x")));
        NoSecret(Reals(r => r.Person(text, "Yazar", "x")));
        NoSecret(Reals(r => r.Company("Örnek AŞ " + text, "x")));
        NoSecret(Reals(r => r.Program("Örnek " + text, "x")));
        NoSecret(Reals(r => r.Device("Örnek " + text, "x")));
        NoSecret(Reals(r => r.Serial("0001 " + text, "x")));
        NoSecret(Reals(r => r.Template(text, "x")));
    }

    [Theory]
    [InlineData("Ayşe access_token=JETON")]
    [InlineData("Ayşe AccountKey=JETON")]
    [InlineData("Ayşe parola: Parola1")]
    [InlineData("sip:ali%3AParola1@ornek-srv")]
    [InlineData("https ://ali:Parola1%40ornek-srv")]
    [InlineData("file:/ali:Parola1%2540ornek-srv/x")]
    public void Ad_alanina_yazilan_sir_gosterilmez(string text)
    {
        NoSecret(Reals(r => r.Person(text, "Yazar", "x")));
        NoSecret(Reals(r => r.Company(text, "x")));
        NoSecret(Reals(r => r.Program(text, "x")));
        NoSecret(Reals(r => r.Template(text, "x")));
    }

    [Theory]
    [InlineData("Data Source=ali/Parola1@ornek-srv:1521/db")]
    [InlineData("Data Source=ali:Parola1@ornek-srv")]
    [InlineData("Data Source=\"ornek-srv;Password=Parola1\"")]
    [InlineData("Server=ornek-srv;User ID=ali/Parola1@ornek-srv")]
    [InlineData("Server=//ali:Parola1@ornek-srv/db")]
    public void Veri_baglantisinin_sunucu_ve_kullanici_alaninda_sir_kalmaz(string text) => NoSecret(Reals(r => r.Connection(text, "x")));

    [Theory]
    [InlineData("Server=tcp:ornek-srv,1433;Database=x", "ornek-srv")]
    [InlineData("Data Source=TCP: ornek-srv\\SQL1", "ornek-srv")]
    [InlineData("Server=admin:tcp:ornek-srv", "ornek-srv")]
    [InlineData("Server=np:\\\\ornek-srv\\pipe\\sql\\query", "ornek-srv")]
    [InlineData("Server=tcp:ali:Parola1@ornek-srv,1433", "ornek-srv")]
    [InlineData("Server=tcp-ornek", "tcp-ornek")]
    public void Baglanti_turu_sunucu_adi_sanilmaz(string text, string server)
    {
        var reals = Reals(r => r.Connection(text, "x"));
        NoSecret(reals);
        Assert.Contains(server, reals);
        Assert.DoesNotContain(reals, r => r is "tcp" or "np" or "admin");
    }

    [Theory]
    [InlineData("Server=np:\\\\.\\pipe\\sql\\query")]
    [InlineData("Server=tcp:localhost,1433")]
    public void Bu_bilgisayardaki_veri_tabani_iz_sayilmaz(string text) => Assert.Empty(Reals(r => r.Connection(text, "x")));

    /// <summary>Düzeltme olağan değerleri bozmamalı.</summary>
    [Theory]
    [InlineData(@"C:\C# projeleri\a.docx", @"C:\C# projeleri\a.docx")]
    [InlineData("Eposta:ali@ornek.example", "ali@ornek.example")]
    [InlineData(@"C:\ali@ornek.example\x", "ali@ornek.example")]
    public void Olagan_deger_yine_bulunur(string text, string expected) => Assert.Contains(expected, Reals(r => r.Text(text, "x")));

    [Fact]
    public void Olagan_yazar_ve_eposta_birlikte_bulunur() =>
        Assert.Equal(["Ayşe Örnek /", "ali@ornek.example"], Reals(r => r.Person("Ayşe Örnek / ali@ornek.example", "Yazar", "x")));

    [Fact]
    public void Olagan_program_ve_bagli_dosya_adi_degismez()
    {
        Assert.Equal(["cairo 1.16.0 (https://cairographics.org)"], Reals(r => r.Program("cairo 1.16.0 (https://cairographics.org)", "x")));
        Assert.Equal(["Alt/Liste 2.xlsx"], Reals(r => r.Address("Alt/Liste%202.xlsx", "x")));
    }
}
