using static Crypton.DocLeak.Tests.Helpers;

namespace Crypton.DocLeak.Tests;

public class PhotoTests
{
    [Fact]
    public void Konum_yalnizca_var_diye_yazilir()
    {
        var row = Read("a.jpg", SampleFiles.Photo("Örnek Kamera K1", hasLocation: true));
        Assert.Null(row.Problem);
        var location = Assert.Single(row.Traces, t => t.Kind == LeakKind.Location);
        Assert.Equal(("Konum bilgisi var", "Konum bilgisi var"), (location.Name.Alias, location.Real()));
        Assert.Equal(["Örnek Kamera K1"], row.Reals(LeakKind.Software));
    }

    [Fact]
    public void Konum_yoksa_ya_da_bossa_konum_denmez()
    {
        Assert.True(Read("a.jpg", SampleFiles.Photo()).IsNoTrace);
        var photo = SampleFiles.Photo(hasLocation: true);
        var values = photo.Length - 6 - 24; // son 24 bayt enlem ve boylam değeri, ardından SOS ve EOI
        Array.Clear(photo, values, 24);
        Assert.DoesNotContain(Read("a.jpg", photo).Traces, t => t.Kind == LeakKind.Location);
    }

    [Fact]
    public void XMP_konumu_ve_yazari_okunur_deger_tasinmaz()
    {
        var xmp = Encoding.UTF8.GetBytes("http://ns.adobe.com/xap/1.0/\0<x xmlns:exif='e' xmlns:dc='d' exif:GPSLatitude='41,1.5N'><dc:creator>Ece Misal</dc:creator></x>");
        byte[] photo = [0xFF, 0xD8, 0xFF, 0xE1, (byte)((xmp.Length + 2) >> 8), (byte)(xmp.Length + 2), .. xmp, 0xFF, 0xDA];
        var row = Read("a.jpg", photo);
        Assert.Contains(row.Traces, t => t.Kind == LeakKind.Location);
        Assert.Equal(["Ece Misal"], row.Reals(LeakKind.People));
        Assert.DoesNotContain("41,1", string.Join('|', row.Traces.Select(t => t.Real())));
    }
}
