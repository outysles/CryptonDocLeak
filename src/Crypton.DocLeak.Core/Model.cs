using System.ComponentModel;

namespace Crypton.DocLeak.Core;

/// <summary>Önem etiketinin görünüşü (Theme: ToneBadge).</summary>
public enum Tone { None, Low, Medium, High, Incomplete }

/// <summary>Bilgi türleri. Simgeler temada "Icon" + ad olarak durur.</summary>
public enum LeakKind { People, Servers, Location, DeletedText, Paths, Emails, Software }
public enum DocType { Word, Excel, PowerPoint, Pdf, Photo }

/// <summary>Ekranda görünen ad. Baştan takma adı yazar; gerçek ad yalnızca kullanıcı onaylarsa görünür.
/// Aynı değer için aynı nesne kullanılır, böylece her yerde aynı takma ad çıkar.</summary>
public sealed class MaskedName(string alias, string? real = null) : INotifyPropertyChanged
{
    private bool _show;
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Alias => alias;
    public string Display => _show && real != null ? real : alias;
    public bool Show
    {
        set
        {
            if (_show == value) return;
            _show = value;
            PropertyChanged?.Invoke(this, new(nameof(Display)));
        }
    }
}

/// <summary>Dosyadaki tek iz: ne, nerede.</summary>
public sealed record TraceRow(LeakKind Kind, MaskedName Name, string What, string Where, Tone Tone);

public sealed record Step(int No, string Text);

/// <summary>Bir bilginin kaç dosyada geçtiği.</summary>
public sealed record LeakValue(MaskedName Name, int FileCount, int GroupFileCount);

public sealed class LeakGroup(LeakKind kind, Tone tone, int fileCount, IReadOnlyList<LeakValue> values)
{
    private const int Shown = 20;
    public LeakKind Kind => kind;
    public Tone Tone => tone;
    public string ToneText => Texts.Tone(tone);
    public string Title => Texts.Title(kind);
    public string Short => Texts.Short(kind);
    public string AttackerUse => Texts.AttackerUse(kind);
    public string Advice => Texts.Advice(kind);
    public int FileCount => fileCount;
    /// <summary>En çok geçenler. Konum ve silinmiş metinde boştur: içerik okunmaz, yalnızca "var" denir.</summary>
    public IReadOnlyList<LeakValue> TopValues { get; } = values.Take(Shown).ToList();
    public bool HasValues => values.Count > 0;
    public string? ValuesNote => values.Count == 0 ? Texts.NoValues(kind) : values.Count > Shown ? $"ve {values.Count - Shown} farklı bilgi daha. Tamamı dosya ayrıntılarında." : null;
    public string ShowFilesText => fileCount == 1 ? "Bu dosyayı göster" : $"Bu {fileCount} dosyayı göster";
    public string AutomationName => $"{Title}, önem {ToneText}, {fileCount} dosya";
}

public sealed class FileRow(MaskedName name, MaskedName folder, DocType type, string extension, IReadOnlyList<TraceRow> traces, FileProblem? problem = null)
{
    public MaskedName Name => name;
    public MaskedName Folder => folder;
    public DocType Type => type;
    /// <summary>Büyük harfli uzantı: DOCX.</summary>
    public string Extension => extension;
    public string TypeText => Texts.Type(type);
    public IReadOnlyList<TraceRow> Traces => traces;
    public bool HasTraces => traces.Count > 0;

    /// <summary>Doluysa dosya okunamadı, eksik okundu ya da buluttan inmedi; böyle dosyaya "iz yok" denmez.</summary>
    public FileProblem? Problem => problem;
    public bool IsIncomplete => problem != null;
    public bool IsNoTrace => !HasTraces && !IsIncomplete;

    /// <summary>İz bulunduysa en yüksek önem; bulunmadıysa eksik okunma öne çıkar.</summary>
    public Tone Tone => HasTraces ? traces.Max(t => t.Tone) : IsIncomplete ? Tone.Incomplete : Tone.None;
    public string ToneText => Tone == Tone.Incomplete ? problem!.Short : Texts.Tone(Tone);
    public string CountText => HasTraces ? $"{traces.Count} iz" + (IsIncomplete ? ", " + problem!.Short.ToLower(Texts.Turkish) : "") : IsIncomplete ? "temiz sayılmaz" : "iz görülmedi";
    public IReadOnlyList<Step> CleanSteps { get; } = Texts.CleanSteps(type, traces);
}

/// <summary>Dosyaya neden tam bakılamadığı. Short etikette durur ("Okunamadı", "Eksik okundu", "Bakılmadı").</summary>
public sealed record FileProblem(string Short, string Title, string Text, string Advice)
{
    public static FileProblem OldFormat(string extension) => new("Okunamadı", $"Eski dosya biçimi ({extension})", "Bu biçimi okuyamıyoruz, içinde ne kaldığını bilmiyoruz.", "Office’te açıp yeni biçimde kaydedin, sonra o kopyayı tarayın.");
    public static readonly FileProblem Encrypted = new("Okunamadı", "Dosya şifreli", "Parola korumalı olduğu için içine bakamadık.", "Parolasız bir kopya oluşturup onu tarayın.");
    public static readonly FileProblem Broken = new("Okunamadı", "Dosya bozuk görünüyor", "İç yapısı beklenen biçimde değil.", "Dosyayı kendi programında açıp yeniden kaydedin, sonra tarayın.");
    public static readonly FileProblem Limited = new("Eksik okundu", "Dosyanın tamamına bakılamadı", "Çok büyük ya da çok karmaşık olduğu için okumayı güvenli sınırda durdurduk. Bakmadığımız kısımda iz olabilir.", "Dosyayı küçültüp ya da yeniden kaydedip bir daha tarayın.");
    public static readonly FileProblem Partial = new("Eksik okundu", "Dosyanın bir bölümü okunamadı", "Bazı iç bölümler bozuk ya da tanımadığımız biçimde. Oralarda iz olabilir.", "Dosyayı kendi programında açıp yeniden kaydedin, sonra tarayın.");
    public static readonly FileProblem Embedded = new("Eksik okundu", "İçinde bakamadığımız bir ek var", "Dosyanın içinde makro (küçük program), ek dosya ya da gömülü nesne var. Bunların içini okuyamıyoruz.", "Eki ayrı dosya olarak kaydedip tarayın ya da gerekmiyorsa kopyadan silin.");
    public static readonly FileProblem NoAccess = new("Okunamadı", "Dosya açılamadı", "Başka bir program kullanıyor olabilir ya da açma izniniz yok.", "Dosyayı kullanan programı kapatıp yeniden tarayın.");
    public static readonly FileProblem Link = new("Bakılmadı", "Dosya değil, bağlantı", "Başka yerdeki bir dosyayı gösteriyor. Bağlantıların gösterdiği yere gitmiyoruz.", "Asıl dosyanın bulunduğu klasörü tarayın.");
    public static readonly FileProblem OfficeTemp = new("Bakılmadı", "Office’in geçici dosyası", "Belge açıkken oluşur ve içinde kullanıcı adı bulunabilir. İçine bakmadık.", "Bu dosyayı kimseye göndermeyin. Belgeyi kapatınca genellikle kendiliğinden silinir.");
    public static readonly FileProblem CloudOnly = new("Bakılmadı", "Buluttan inmemiş, bakılmadı", "Dosyanın içeriği bu bilgisayarda değil. İnternete çıkmadığımız için indirmedik.", "Dosyayı bilgisayarınıza indirin, sonra yeniden tarayın.");
}
