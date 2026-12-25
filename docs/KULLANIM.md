# Crypton DocLeak kullanımı

## Başlangıç

1. `CryptonDocLeak.exe` dosyasını açın. Kurulum ve yönetici izni gerekmez. İndirilenler klasöründe değil, içinde başka dosya olmayan bir klasörde açın; yanındaki sahte bir dosya uygulamayla birlikte yüklenebilir.
2. Bakılacak klasörü pencereye bırakın ya da **Klasör seç**'e basın (Ctrl+O). Tarama hemen başlar. **Durdur** ile vazgeçebilirsiniz; yeniden taramak için F5.
3. **Saldırgan ne öğrenir** sayfasında bilgi türlerini, **Dosyalar** sayfasında her dosyada neyin nerede kaldığını ve nasıl temizleneceğini görün.
4. **Rapor** sayfasından sonucu web sayfası (HTML) ya da tablo (CSV) olarak kaydedin.

## Hangi dosyalara bakar?

| Tür | Uzantılar | Baktığı yerler |
|---|---|---|
| Word | docx, docm, dotx, dotm | Belge özellikleri, yorum ve değişiklik yazarları, silinmiş görünen metin, şablon ve dış bağlantı adresleri |
| Excel | xlsx, xlsm, xltx, xltm | Belge özellikleri, dosyanın kaydedildiği klasör, yorum yazarları, dış bağlantılar, veri bağlantısındaki sunucu adı |
| PowerPoint | pptx, pptm, ppsx, ppsm, potx, potm | Belge özellikleri, yorum yazarları, dış bağlantılar |
| PDF | pdf | Belge bilgileri, XMP (dosya bilgilerinin ikinci kaydı), yorum yazarları, bağlantı ve bağlı dosya adresleri |
| Fotoğraf | jpg, jpeg, jpe, jfif | Konum olup olmadığı, cihaz modeli ve seri numarası, yazar, kullanılan program |

Office ve PDF dosyalarının içindeki JPEG fotoğraflara, Office dosyasına gömülü yeni tür Office belgelerine de aynı şekilde bakar.

## Sonuçlar ne demek?

| Yazı | Anlamı |
|---|---|
| Yüksek, Orta, Düşük | Dosyada iz var. Etiket, izin saldırganın işine ne kadar yarayacağını anlatır. |
| İz yok | Baktığımız yerlerde iz görmedik. Dosya temiz demek değildir. |
| Okunamadı | Şifreli, bozuk, açılamayan ya da eski biçimde (.doc, .xls, .ppt) dosya. İçinde ne kaldığını bilmiyoruz. |
| Eksik okundu | Bir bölümü okunamadı, dosya güvenli sınırı aştı ya da içinde bakamadığımız bir ek veya makro (küçük program) var. |
| Bakılmadı | Buluttan inmemiş dosya, başka yeri gösteren bağlantı ya da Office'in geçici dosyası. |

## Adlar neden gizli?

Kişi, kullanıcı, dosya, klasör, sunucu ve e-posta adları baştan "Kişi 1", "Sunucu 1" gibi yazılır. Aynı değer bir tarama boyunca aynı adı alır. **Adları göster** gerçek adları yalnızca ekranda açar; yeni taramada yeniden gizlenir. Rapor her zaman gizli kalır.

Şu bilgiler ekranda da raporda da hiç gösterilmez: konumun kendisi, silinmiş metnin içeriği, adreslerdeki parola, jeton (giriş anahtarı) ve sorgu kısmı.

## Bilmeniz gerekenler

- Dosyaları değiştirmez ve temizlemez; adımları gösterir, işlemi siz yaparsınız. Temizliği her zaman bir kopyada yapın.
- İnternete çıkmaz. Bulduğu adresi ve ağ yolunu açmaz. Seçtiğiniz klasör bir ağ sürücüsündeyse dosyaları oradan okur.
- Sayfadaki yazıya, hücrelere ve resmin üzerindeki yazıya bakmaz. PNG, TIFF ve HEIC gibi diğer resim türlerinin bilgilerini okumaz.
- Klasör bağlantılarına girmez. Girmediği ya da açamadığı klasör sayısını sonuçta yazar.
- PDF'nin sayfaya konmuş imzasındaki imzacı adını ve XFA (eski tür elektronik form) içindeki bilgileri okumaz. Böyle bir dosyada bunun için ayrıca uyarı çıkmaz.
- Bazı telefonlar JPEG'in sonuna ikinci bir resim ekler (MPF). Yalnızca ilk resmin bilgilerine bakar, ikinciye bakmaz ve bunun için ayrıca uyarı çıkmaz.
- 64 MB'tan büyük PDF'nin içine hiç bakılmaz: "Eksik okundu" yazılır, izleri gösterilmez ve temiz sayılmaz.
- Bir dosya en çok 20 saniye okunur; süre dolarsa o ana kadar bulunanlar gösterilir ve "Eksik okundu" yazılır.
- Bir taramada en çok 20.000 dosyaya bakılır; sınır aşılırsa sonuçta yazar.
- Dosyada Office sürümü 16 yazıyorsa bir şey söylenmez: bu numara Office 2016 ile 365'i ayırmaz.
- Bazı programlar kendini eski bir Office gibi yazar; eski sürüm uyarısı bu yüzden yanılabilir.
- Office menülerinin adı sürüme göre biraz farklı olabilir.

## Komut satırı

```text
CryptonDocLeak.exe            normal açılış
CryptonDocLeak.exe --demo     uydurma bir şirketin örnek verisiyle açılır, diske bakmaz
```
