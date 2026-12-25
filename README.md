<p align="center">
  <img src="docs/readme-hero.png" alt="Crypton DocLeak" width="100%">
</p>

# Crypton DocLeak

> Dışarı göndereceğiniz dosyaların içinde hangi bilgilerin kaldığını saldırgan gözüyle gösterir

Crypton DocLeak, seçtiğiniz klasördeki Word, Excel, PowerPoint, PDF ve JPEG dosyalarının sayfada görünmeyen bilgilerine bakar. Kişi ve kullanıcı adı, klasör yolu, sunucu adı, konum ya da silinmiş görünen metin gibi izleri bulur; bunların saldırganın işine nasıl yarayacağını ve nasıl temizleneceğini düz Türkçe anlatır. Bir teklifi ya da fotoğrafı göndermeden önce içinde ne kaldığını görmenizi sağlar.

## Öne çıkanlar

- **Yedi bilgi türü:** kişiler ve kullanıcı adları, sunucular ve iç adresler, konum, silinmiş görünen metin, klasör yolları, e-posta adresleri, yazılım ve sürüm
- **Saldırgan gözüyle anlatım:** her bilgi türü için ne işe yarayacağı, kaç dosyada geçtiği ve ne yapılabileceği
- **Dosya dosya ayrıntı:** hangi izin nerede kaldığı ve o dosyaya uygun temizleme adımları
- **Belgenin içindekiler:** Office ve PDF dosyalarındaki JPEG fotoğraflara, Office dosyasına gömülü yeni tür Office belgelerine de bakar
- **Gizli adlar:** ekranda baştan "Kişi 1", "Sunucu 1" yazar; gerçek adlar yalnızca siz isterseniz ekranda açılır
- **Dürüst sonuç:** okuyamadığı ya da eksik okuduğu dosyayı ayrı gösterir, temiz saymaz; "İz yok" da temiz demek değildir
- **Raporlar:** HTML ve CSV (Excel formül enjeksiyonuna karşı korumalı); adlar raporda her zaman gizlidir

## Komut satırı

```text
CryptonDocLeak.exe            normal açılış
CryptonDocLeak.exe --demo     uydurma örnek veriyle açılır, diskteki dosyalara bakmaz
```

## Güvenlik ve sınırlar

- Salt okunur: dosyalarınızı değiştirmez ve temizlemez; adımları gösterir, işlemi siz yaparsınız
- İnternete çıkmaz, bulduğu adresleri açmaz; telemetri yok. Seçtiğiniz klasör ağ sürücüsündeyse dosyaları oradan okur
- Eski .doc, .xls, .ppt ve şifreli dosyalar okunamaz; "Okunamadı" yazılır, temiz sayılmaz
- 64 MB'tan büyük PDF'nin içine hiç bakılmaz; "Eksik okundu" yazılır, temiz sayılmaz
- Sayfadaki yazıya, hücrelere ve resmin üzerindeki yazıya bakmaz; PNG, TIFF ve HEIC resimlerin bilgilerini okumaz
- Telefonların JPEG sonuna eklediği ikinci resme (MPF), PDF'deki imzacı adına ve XFA formlarına bakmaz; bunlar için ayrıca uyarı da çıkmaz
- Buluttan inmemiş dosyaları indirmez, klasör bağlantılarına girmez; bir taramada en çok 20.000 dosyaya bakar
- Konumun kendisini ve silinmiş metnin içeriğini göstermez, yalnızca bulunduğunu söyler
- Testler uydurma örnek dosyalarla yapıldı

### Denenmeyenler

- Gerçek OneDrive klasörü ve Microsoft Office'in kendi yazdığı dosyalar
- Gerçek telefon fotoğrafları ve başka programların ürettiği gerçek PDF dosyaları
- Klasörü sürükleyip bırakma, klasör seçme penceresi ve rapor kaydetme penceresi elle denenmedi
- "Adları göster" onay penceresi, klavye kısayolları ve ekran okuyucu elle denenmedi
- Ağ sürücüsündeki klasör, çok büyük gerçek arşiv ve farklı ekran ölçekleri (%125, %150)

## Hızlı başlangıç

Hazır EXE: [Releases](https://github.com/outysles/CryptonDocLeak/releases/latest) sayfasından indirin. Kurulum gerekmez. Dosyayı içinde başka dosya olmayan bir klasörde açın. İmzalı olmadığı için Windows uyarı gösterebilir; `SHA256SUMS.txt` ile doğrulayabilirsiniz.

Kaynaktan derlemek için:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
# → dist\CryptonDocLeak.exe
```

Derleme için .NET 10 SDK gerekir. Ayrıntılı kullanım: [docs/KULLANIM.md](docs/KULLANIM.md)

## Yetkili kullanım

Yalnızca size ait veya yazılı yetkiniz olan dosyalarda kullanın. Araç savunma, denetim ve farkındalık amaçlıdır; kötüye kullanım sorumluluğu kullanıcıya aittir.

---

<sub>.NET 10 · WPF · Türkçe arayüz · Crypton araç ailesinin bir parçasıdır.</sub>
