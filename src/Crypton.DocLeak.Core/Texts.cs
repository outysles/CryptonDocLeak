using System.Globalization;

namespace Crypton.DocLeak.Core;

/// <summary>Ekrandaki sabit metinler.</summary>
public static class Texts
{
    public static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Tone(Tone tone) => tone switch
    {
        Core.Tone.High => "Yüksek",
        Core.Tone.Medium => "Orta",
        Core.Tone.Low => "Düşük",
        Core.Tone.Incomplete => "Eksik",
        _ => "İz yok",
    };

    public static string Type(DocType type) => type switch
    {
        DocType.Word => "Word belgesi",
        DocType.Excel => "Excel tablosu",
        DocType.PowerPoint => "PowerPoint sunusu",
        DocType.Pdf => "PDF belgesi",
        _ => "Fotoğraf",
    };

    public static string Title(LeakKind kind) => kind switch
    {
        LeakKind.People => "Kişiler ve kullanıcı adları",
        LeakKind.Servers => "Sunucular ve iç adresler",
        LeakKind.Location => "Konum bilgisi",
        LeakKind.DeletedText => "Silinmiş görünen metin",
        LeakKind.Paths => "Klasör yolları",
        LeakKind.Emails => "E-posta adresleri",
        _ => "Yazılım ve sürüm",
    };

    public static string Short(LeakKind kind) => kind switch
    {
        LeakKind.People => "Hedef seçmeye yarar",
        LeakKind.Servers => "İç ağdaki adları verir",
        LeakKind.Location => "Çekildiği yeri gösterebilir",
        LeakKind.DeletedText => "Sildiğiniz cümle okunabilir",
        LeakKind.Paths => "Klasör düzeninizi anlatır",
        LeakKind.Emails => "Sahte e-postaya hedef olur",
        _ => "Programlarınızı ele verir",
    };

    public static string AttackerUse(LeakKind kind) => kind switch
    {
        LeakKind.People => "Çalışanın adını ve bilgisayardaki kullanıcı adını öğrenir. Oturum adını tahmin edebilir, tanıdık birinden gelmiş gibi sahte e-posta yazabilir.",
        LeakKind.Servers => "Şirket içindeki dosya sunucusunun ya da iç adresin adını öğrenir. İçeri girmeyi başarırsa nereye bakacağını önceden bilir.",
        LeakKind.Location => "Fotoğrafın içindeki konumdan çekildiği yeri bulabilir. Burası bir ev, depo ya da şantiye olabilir.",
        LeakKind.DeletedText => "Değişiklik izleme açık kaldıysa silinen cümleyi geri okuyabilir. Eski fiyat ya da iç yazışma böyle dışarı çıkar.",
        LeakKind.Paths => "Klasör adlarından kullanıcı adını, müşteri ya da proje adlarını ve dosyaların nasıl saklandığını öğrenir.",
        LeakKind.Emails => "Oltalama (kandırma amaçlı sahte e-posta) için doğrudan yazabileceği adresi öğrenir.",
        _ => "Kullanılan programı ve sürümü öğrenir. Sürüm eskiyse bilinen açıklarını deneyebilir.",
    };

    public static string Advice(LeakKind kind) => kind switch
    {
        LeakKind.Location => "Fotoğrafı göndermeden önce konumu kaldırılmış bir kopya oluşturun.",
        LeakKind.DeletedText => "Kopyada izlenen değişiklikleri kabul edin ya da reddedin, yorumları silin.",
        LeakKind.Servers => "Kopyada dış bağlantıları kesin, şablon bağlantısını kaldırın.",
        LeakKind.Software => "Office’i güncel tutun, belge özelliklerini kopyadan kaldırın.",
        _ => "Dosyanın kopyasında kişisel bilgileri kaldırın. Adımlar dosya ayrıntısında.",
    };

    public static string? NoValues(LeakKind kind) => kind switch
    {
        LeakKind.Location => "Yalnızca konum olduğunu söyleriz. Koordinatı göstermeyiz ve rapora yazmayız.",
        LeakKind.DeletedText => "Yalnızca silinmiş görünen metin olduğunu söyleriz. İçeriğini göstermeyiz ve rapora yazmayız.",
        _ => null,
    };

    /// <summary>Yalnızca bu dosyada bulunan izlere uyan adımlar.</summary>
    public static IReadOnlyList<Step> CleanSteps(DocType type, IReadOnlyList<TraceRow> traces)
    {
        if (traces.Count == 0) return [];
        bool Has(LeakKind kind) => traces.Any(t => t.Kind == kind);
        List<string> steps = ["Dosyanın bir kopyasını alın, işlemi kopyada yapın."];
        switch (type)
        {
            case DocType.Pdf:
                steps.Add("Kaynak belge (Word, Excel) elinizdeyse önce onu temizleyin, sonra PDF’yi yeniden oluşturun.");
                steps.Add("Kaynak yoksa PDF düzenleyicinizde belge özelliklerini açıp yazar, başlık ve anahtar sözcük alanlarını silin.");
                break;
            case DocType.Photo:
                steps.Add("Fotoğrafa sağ tıklayıp Özellikler > Ayrıntılar sekmesini açın.");
                steps.Add("Alttaki “Özellikleri ve Kişisel Bilgileri Kaldır” bağlantısına tıklayın.");
                steps.Add("Tüm özellikleri kaldırılmış bir kopya oluşturmayı seçin ve o kopyayı gönderin.");
                break;
            default:
                if (Has(LeakKind.DeletedText)) steps.Add("Gözden Geçir sekmesinde izlenen değişiklikleri kabul edin ya da reddedin, yorumları silin.");
                if (Has(LeakKind.Location)) steps.Add("Belgedeki fotoğrafı silin, konumu kaldırılmış kopyasını ekleyin.");
                if (Has(LeakKind.Servers)) steps.Add(type == DocType.Excel ? "Veri sekmesindeki bağlantı düzenleme ekranından dış bağlantıları kesin." : "Başka dosyaya ya da ağdaki şablona giden bağlantıları kaldırın.");
                steps.Add("Dosya > Bilgi sayfasındaki sorun denetimi menüsünden Belge Denetle’yi açın.");
                steps.Add("Belge özellikleri ve kişisel bilgiler için “Tümünü Kaldır”ı seçip kaydedin.");
                break;
        }
        steps.Add("Kopyayı DocLeak ile yeniden tarayın, sonra gönderin.");
        return steps.Select((text, i) => new Step(i + 1, text)).ToList();
    }
}
