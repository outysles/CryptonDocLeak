using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Crypton.DocLeak.Core;

/// <summary>Aynı değere tarama boyunca hep aynı nesneyi, dolayısıyla aynı takma adı verir.</summary>
internal sealed class AliasBook
{
    private readonly Dictionary<(string Prefix, string Key), MaskedName> _names = [];
    private readonly Dictionary<string, int> _counts = [];

    public MaskedName Get(string prefix, string real)
    {
        var key = (prefix, real.ToUpperInvariant());
        if (_names.TryGetValue(key, out var name)) return name;
        var no = _counts[prefix] = _counts.GetValueOrDefault(prefix) + 1;
        return _names[key] = new($"{prefix} {no}", real);
    }

    /// <summary>Gizli bir değer taşımayan sabit yazı: "Konum bilgisi var".</summary>
    public MaskedName Fixed(string text)
    {
        if (!_names.TryGetValue(("", text), out var name)) _names[("", text)] = name = new(text);
        return name;
    }
}

/// <summary>Okuyucuların bulduğu ham değerleri kurallardan geçirir ve bir dosyanın izlerini toplar.</summary>
internal sealed class LeakRules(AliasBook names)
{
    private const int MaxTraces = 100, MaxText = 32_000;
    private const RegexOptions Safe = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    private static readonly Regex Email = new(@"[\w.%+\-]{1,64}@[\w\-]+(?:\.[\w\-]+)+", Safe);
    private static readonly Regex Url = new(@"\b[a-z][a-z0-9+.\-]{1,20}://[^\s""<>]+", Safe);
    private static readonly Regex DrivePath = new(@"\b[a-z]:[\\/][^<>:""|?*;,\r\n\t]*", Safe);
    private static readonly Regex UncPath = new(@"\\\\[\w.\-?$@]+(?:\\[^<>:""|?*;,\r\n\t\\]+)*", Safe);
    private static readonly Regex HomePath = new(@"(?:^|\s)/(?:Users|home)/[^\s/<>:""|?*;,]+(?:/[^\s<>:""|?*;,]*)?", Safe);
    private static readonly Regex InternalName = new(@"[\w\-]+(?:\.[\w\-]+)*\.(?:local|lan|intranet|internal|corp)\b", Safe);
    private static readonly Regex UserFolder = new(@"(?:^|[\\/])(?:Users|Documents and Settings|Kullanıcılar|home)[\\/]([^\\/]+)", Safe);
    private static readonly Regex PrivateIp = new(@"^(?:10\.\d+\.\d+\.\d+|192\.168\.\d+\.\d+|172\.(?:1[6-9]|2\d|3[01])\.\d+\.\d+|169\.254\.\d+\.\d+)$", Safe);
    private static readonly Regex Secret = new(@"\b[\w\-]*(?:password|passwd|pwd|parola|şifre|sifre|token|jeton|secret|(?:api|account|access|private|shared)[_\-]?key|sig|signature|sessionid|jwt)\s*[=:]\s*(?:""[^""]*""|'[^']*'|\S+)", Safe);
    // "https://ad:parola@sunucu"; parolada boşluk ya da tırnak da olabilir.
    private static readonly Regex UrlUser = new(@"((?:\b[a-z][a-z0-9+.\-]{1,20}:)?(?://|\\\\))[^\s/\\:@]*:([^/\\@]{1,64})@", Safe);
    private static readonly Regex UrlPort = new(@"^\d{1,5}[\s""<>,;)]", Safe);
    // Başında tür yazmayan "ad:parola@sunucu" ve "\\ad@sunucu"
    private static readonly Regex BareUser = new(@"([\w.+\-%]*):[^\s;,\\/][^\s;,]*@", Safe);
    private static readonly Regex NetUser = new(@"(//|\\\\)[^\s/\\]*@", Safe);
    private static readonly Regex DavPort = new(@"@(?:SSL(?:@\d+)?|\d+)$", Safe);
    private static readonly Regex SqlProtocol = new(@"^(?:(?:tcp|np|lpc|admin)\s*:\s*)+", Safe);
    private static readonly Regex HostName = new(@"^[\w.\-$ :\[\]]+$", Safe);
    private static readonly HashSet<string> MailLabels = new(["e-posta", "eposta", "posta", "email", "e-mail", "mail", "mailto", "smtp", "sip", "to", "from", "cc", "bcc", "kime", "kimden", "yazar", "author", "iletişim", "contact"], StringComparer.OrdinalIgnoreCase);
    private static readonly Regex OldOffice = new(@"\b(Office|Word|Excel|PowerPoint)\b.{0,12}\b(2003|2007|2010|2013)\b", Safe);
    private static readonly HashSet<string> NoName = new(["Author", "Yazar", "Unknown Author", "anonymous", "unspecified", "Unknown", "Bilinmiyor", "Microsoft Office User", "Windows User", "Windows Kullanıcısı", "User", "Kullanıcı"], StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> NoUser = new(["Public", "Default", "Default User", "All Users", "Shared", "Ortak"], StringComparer.OrdinalIgnoreCase);
    private static readonly string[] Tools = ["openpyxl", "python-docx", "python-pptx", "Apache POI", "XlsxWriter", "docx4j", "PHPWord", "PhpSpreadsheet"];

    private sealed class Entry
    {
        public readonly List<string> What = [], Where = [];
        public Tone Tone;
    }

    private readonly Dictionary<(LeakKind Kind, MaskedName Name), Entry> _found = [];

    /// <summary>Dosyaya tam bakılamadıysa ilk neden.</summary>
    public FileProblem? Problem { get; private set; }
    public void Incomplete(FileProblem problem) => Problem ??= problem;

    /// <summary>Aynı bilgi bir dosyada birkaç yerde geçerse tek satır olur.</summary>
    public IReadOnlyList<TraceRow> Traces => [.. _found.OrderBy(f => f.Key.Kind).ThenByDescending(f => f.Value.Tone).Select(f =>
        new TraceRow(f.Key.Kind, f.Key.Name, Join(f.Value.What), Join(f.Value.Where), f.Value.Tone))];

    private static string Join(List<string> parts) =>
        string.Join(", ", parts.Take(3).Select((p, i) => i == 0 || p.StartsWith("PDF", StringComparison.Ordinal) ? p : char.ToLower(p[0], Texts.Turkish) + p[1..]));

    private void Add(LeakKind kind, MaskedName name, string what, string where, Tone tone)
    {
        if (!_found.TryGetValue((kind, name), out var entry))
        {
            if (_found.Count >= MaxTraces) { Incomplete(FileProblem.Limited); return; }
            _found[(kind, name)] = entry = new();
        }
        if (!entry.What.Contains(what)) entry.What.Add(what);
        if (!entry.Where.Contains(where)) entry.Where.Add(where);
        if (tone > entry.Tone) entry.Tone = tone;
    }

    /// <summary>Görünmez ve yazı yönünü çeviren karakterleri atar, boşlukları sadeleştirir.</summary>
    internal static string Clean(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var sb = new StringBuilder(Math.Min(raw.Length, MaxText));
        foreach (var rune in raw.EnumerateRunes())
        {
            if (sb.Length >= MaxText) break;
            if (Rune.IsWhiteSpace(rune)) { if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' '); }
            else if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse)) sb.Append(rune);
        }
        return sb.ToString().Trim().Normalize();
    }

    private string Prepare(string? raw)
    {
        if (raw?.Length > MaxText) Incomplete(FileProblem.Limited);
        return Clean(raw);
    }

    /// <summary>Tam genişlikteki "：＠／" gibi benzer işaretler ayraç denetiminden kaçmasın.</summary>
    private static string Plain(string s)
    {
        const string wide = "：＠／＼？＃％＝﹕﹫﹖﹟﹪﹦﹨", plain = ":@/\\?#%=:@?#%=\\";
        return s.AsSpan().IndexOfAny(wide) < 0 ? s : string.Create(s.Length, s, (to, from) =>
        {
            for (var i = 0; i < to.Length; i++) to[i] = wide.IndexOf(from[i]) is >= 0 and var at ? plain[at] : from[i];
        });
    }

    /// <summary>Adresin içindeki "ad:parola@" ile "parola=…" kısımlarını, başka bir şey aranmadan önce atar.</summary>
    private static string DropSecrets(string text) =>
        Secret.Replace(UrlUser.Replace(Plain(text), m => UrlPort.IsMatch(m.Groups[2].Value) ? m.Value : m.Groups[1].Value), " ");

    /// <summary>Adresler ayrıldıktan sonra kalan yazıdaki "ad:parola@" e-posta sanılmasın. "E-posta:ali@…" olağandır.</summary>
    private string DropUsers(string text, string where)
    {
        text = BareUser.Replace(text, m =>
        {
            // Office kullanıcı kimliği "S::ad@kurum::numara" biçimindedir, parola taşımaz.
            if (MailLabels.Contains(m.Groups[1].Value) && m.Value.Count(c => c == ':') == 1 || m.Value.StartsWith("S::", StringComparison.Ordinal)) return m.Value;
            Unresolved("Parola içerebilen adres", where);
            return " ";
        });
        return NetUser.Replace(text, m => text[(m.Index + m.Length)..] is var rest && (rest.StartsWith("SSL", StringComparison.OrdinalIgnoreCase) || rest.Length > 0 && char.IsAsciiDigit(rest[0])) ? m.Value : m.Groups[1].Value);
    }

    /// <summary>Kişi, kurum, program gibi ad alanı: içine yazılmış adres ayrıca incelenir, adda yalnızca sunucusu kalır.</summary>
    private string Field(string text, string where)
    {
        text = DropSecrets(text);
        if (text.Contains("://", StringComparison.Ordinal)) Text(text, where);
        text = DropUsers(Url.Replace(text, m => UrlHost(m.Value)), where).Trim();
        if (UncPath.IsMatch(text) || DrivePath.IsMatch(text)) { Text(text, where); return ""; }
        // Adda hâlâ "x:y@z" ya da "x/y@z" kaldıysa bu bir ad değil, çözemediğimiz bir adrestir.
        if (Decode(text.Replace(" / ", " "), cut: false) is var open && open.Contains('@') && open.IndexOfAny([':', '/', '\\']) >= 0 && !(open.Split(':') is [var label, var mail] && MailLabels.Contains(label) && mail.IndexOfAny(['/', '\\', '%']) < 0)) { Unresolved("Parola içerebilen adres", where); return ""; }
        return text;
    }

    private static string UrlHost(string url)
    {
        var start = url.IndexOf("://", StringComparison.Ordinal) + 3;
        var host = url[start..].Split('/', '\\', '?', '#')[0];
        return url[..start] + host[(host.LastIndexOf('@') + 1)..].Split(':')[0];
    }

    private static string Short(string s) => s.Length <= 260 ? s : s[..260];

    // Tek tek bilgi türleri

    public void Person(string? raw, string what, string where)
    {
        foreach (var raw1 in DropSecrets(Prepare(raw)).Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var part = Field(raw1, where);
            foreach (Match m in Email.Matches(part)) Mail(m.Value, what, where);
            var name = Email.Replace(part, "").Trim(' ', '<', '>', '(', ')', ',', '"');
            if (name == "" || NoName.Contains(name)) continue;
            if (Tools.Any(t => name.StartsWith(t, StringComparison.OrdinalIgnoreCase))) Program(name, where);
            else if (name.Contains("://")) continue; // adres kısmına yukarıda bakıldı
            else if (name.IndexOf('\\') is > 0 and var slash) User(name[(slash + 1)..], where);
            else Add(LeakKind.People, names.Get("Kişi", Short(name)), what, where, Tone.Medium);
        }
    }

    public void User(string? raw, string where)
    {
        var user = Clean(raw);
        if (user != "" && !NoUser.Contains(user)) Add(LeakKind.People, names.Get("Kullanıcı", Short(user)), "Bilgisayardaki kullanıcı adı", where, Tone.High);
    }

    public void Company(string? raw, string where)
    {
        var name = Field(Prepare(raw), where);
        if (name != "") Add(LeakKind.People, names.Get("Kurum", Short(name)), "Kurum adı", where, Tone.Low);
    }

    private void Mail(string address, string what, string where, Tone tone = Tone.Medium)
    {
        // %3A gibi bir yazım "ad:parola@sunucu" saklayabilir.
        if (address.Contains('%')) Unresolved(what, where);
        else Add(LeakKind.Emails, names.Get("E-posta", address), what, where, tone);
    }

    private void Server(string host, string what, string where, Tone tone = Tone.High) =>
        // Sunucu adında olamayacak bir işaret varsa içinde parola kalmış olabilir; hiç gösterilmez.
        Add(LeakKind.Servers, HostName.IsMatch(host) ? names.Get("Sunucu", Short(host.ToLowerInvariant())) : names.Fixed("Çözülemeyen adres"), what, where, tone);

    private void Unresolved(string what, string where) => Add(LeakKind.Servers, names.Fixed("Çözülemeyen adres"), what, where, Tone.Medium);

    private void Folder(string path, string what, string where, Tone tone = Tone.Medium)
    {
        path = Secret.Replace(CutPath(path), "").TrimEnd(';', '&', ' ');
        // "ad:parola@sunucu/yol": sürücü ya da ağ yolu değilse ilk bölümde @ öncesi atılır.
        if (!IsDrive(path) && !IsNetwork(path) && path.Length > 1 && path.IndexOfAny(['/', '\\'], 1) is > 0 and var slash && path.LastIndexOf('@', slash) is >= 0 and var at) path = path[(at + 1)..];
        // Klasör yolunda sürücü harfi dışında iki nokta olmaz; varsa "ad:parola@sunucu" olabilir.
        if (path.LastIndexOf(':') is var colon && colon >= 0 && !(colon == 1 && IsDrive(path))) { Unresolved(what, where); return; }
        var user = UserFolder.Match(path);
        if (user.Success) User(user.Groups[1].Value, where);
        path = path.TrimEnd('\\', '/', ' ');
        if (path.Length > 2) Add(LeakKind.Paths, names.Get("Yol", Short(path)), what, where, tone);
    }

    public void Program(string? raw, string where)
    {
        var name = Field(Prepare(raw), where);
        if (name == "" || NoName.Contains(name)) return;
        if (OldOffice.Match(name) is { Success: true } old) OldVersion($"{old.Groups[1].Value} {old.Groups[2].Value}", where);
        else Add(LeakKind.Software, names.Get("Program", Short(name)), "Kullanılan program", where, Tone.Low);
    }

    private void OldVersion(string name, string where) => Add(LeakKind.Software, names.Fixed(name), "Artık güncelleme almayan sürüm", where, Tone.Medium);

    /// <summary>16, Office 2016 ile 365'i ayırmaz; hakkında bir şey söylenmez.</summary>
    public void OfficeVersion(string application, string version, string where)
    {
        if (application != "" && !application.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) { Program(application, where); return; }
        if (application.Contains("Macintosh", StringComparison.OrdinalIgnoreCase)) return; // Mac'te numaralar farklı yıllara denk gelir
        var year = version.Split('.')[0] switch { "11" => "2003", "12" => "2007", "14" => "2010", "15" => "2013", _ => null };
        if (year != null) OldVersion("Office " + year, where);
    }

    public void Device(string? raw, string where)
    {
        var name = Field(Prepare(raw), where);
        if (name != "") Add(LeakKind.Software, names.Get("Cihaz", Short(name)), "Cihaz modeli", where, Tone.Low);
    }

    public void Serial(string? raw, string where)
    {
        var no = Field(Prepare(raw), where);
        if (no.Trim('0', ' ') != "") Add(LeakKind.Software, names.Get("Seri numarası", Short(no)), "Cihazın seri numarası", where, Tone.Medium);
    }

    /// <summary>Koordinat buraya hiç gelmez.</summary>
    public void Location(string where) => Add(LeakKind.Location, names.Fixed("Konum bilgisi var"), "Koordinat gösterilmez", where, Tone.High);

    /// <summary>Metnin kendisi buraya hiç gelmez.</summary>
    public void DeletedText(string where) => Add(LeakKind.DeletedText, names.Fixed("Silinmiş görünen metin var"), "Değişiklik izleme kaydı", where, Tone.High);

    /// <summary>Şablon adı; Office'in kendi boş şablonu bilgi taşımaz.</summary>
    public void Template(string? raw, string where)
    {
        var name = Prepare(raw);
        var isPlainName = Plain(name).IndexOfAny(['\\', '/', ':', '?', '#', '%']) < 0;
        if (name == "" || isPlainName && Path.GetFileNameWithoutExtension(name).ToLowerInvariant() is "normal" or "normalemail" or "office theme") return;
        if (!isPlainName) Address(name, where);
        else if ((name = Field(name, where)) != "") Add(LeakKind.Paths, names.Get("Şablon", Short(name)), "Şablon dosyasının adı", where, Tone.Low);
    }

    /// <summary>Serbest metindeki e-posta, yol ve iç adresleri bulur. Parola gibi görünen kısım önce atılır.</summary>
    public void Text(string? raw, string where)
    {
        var text = DropSecrets(Prepare(raw));
        if (text == "") return;
        foreach (Match m in Url.Matches(text)) Address(m.Value, where, isLink: true);
        text = DropUsers(Url.Replace(text, " "), where);
        foreach (Match m in Email.Matches(text)) Mail(m.Value, "E-posta adresi", where);
        text = Email.Replace(text, " ");
        foreach (Match m in UncPath.Matches(text)) Unc(m.Value, where);
        text = UncPath.Replace(text, " ");
        foreach (Match m in DrivePath.Matches(text)) Folder(m.Value.Trim(), "Bilgisayardaki klasör yolu", where);
        foreach (Match m in HomePath.Matches(text)) Folder(m.Value.Trim(), "Bilgisayardaki klasör yolu", where);
        foreach (Match m in InternalName.Matches(text)) Server(m.Value, "Şirket içi adres", where);
    }

    /// <summary>
    /// Bağlantı hedefini yalnızca yazı olarak ayırır; adres açılmaz ve çözülmez.
    /// Kullanıcı bilgisi, parola, jeton ve sorgu kısmı hiçbir yere aktarılmaz.
    /// </summary>
    /// <param name="isLink">Belgedeki sıradan köprü: herkese açık site adresi iz sayılmaz.</param>
    public void Address(string? raw, string where, bool isLink = false)
    {
        var text = Plain(Prepare(raw)).Trim('"', '\'');
        if (text == "" || text[0] == '#') return;
        if (IsNetwork(text)) { Unc(text.Replace('/', '\\'), where); return; }
        if (IsDrive(text)) { Folder(Cut(text), "Bilgisayardaki klasör yolu", where); return; }
        var colon = text.IndexOf(':');
        var scheme = colon > 1 && text[..colon].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.') ? text[..colon].ToLowerInvariant() : "";
        switch (scheme)
        {
            case "file":
                LocalAddress(Decode(text[5..]), where);
                return;
            case "mailto":
                if (Decode(text[7..]) is var target && target.Contains(':')) Unresolved("Bağlantıdaki e-posta adresi", where);
                else if (Email.Match(target) is { Success: true } mail) Mail(mail.Value, "Bağlantıdaki e-posta adresi", where, Tone.Low);
                return;
            case "":
                text = Decode(text).Trim();
                if (IsNetwork(text)) { Unc(text.Replace('/', '\\'), where); return; }
                if (text != "") Folder(text, "Bağlı dosyanın adı", where, Tone.Low);
                return;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Host == "")
        {
            // Sıradan köprü bozuksa geçilir; içinde ad ya da parola olabilecek "…@sunucu" varsa sessizce kaybolmaz.
            if (!isLink || text.Contains("://", StringComparison.Ordinal) && Decode(text).Contains('@')) Unresolved("Dış adres", where);
            return;
        }
        var host = uri.Host;
        var isInternal = !host.Contains('.') && !host.Contains(':') && host != "localhost" || InternalName.IsMatch(host) || PrivateIp.IsMatch(host);
        if (isInternal) Server(host, "Şirket içi adres", where);
        else if (!isLink || host.EndsWith(".sharepoint.com", StringComparison.OrdinalIgnoreCase)) Server(host, "Dış adres", where, Tone.Medium);
        // Paylaşım sitelerinde kişisel klasör adı, kullanıcı adını taşır.
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var personal = Array.FindIndex(parts, p => p.Equals("personal", StringComparison.OrdinalIgnoreCase));
        if (personal >= 0 && personal + 1 < parts.Length && (isInternal || host.EndsWith(".sharepoint.com", StringComparison.OrdinalIgnoreCase))) User(Decode(parts[personal + 1]).Split(';', '#', '&', ':')[0], where);
    }

    private void LocalAddress(string rest, string where)
    {
        var path = rest.Replace('/', '\\');
        var body = path.TrimStart('\\');
        var slashes = path.Length - body.Length;
        if (body.Length > 1 && body[1] is ':' or '|') Folder(body[0] + ":" + body[2..], "Bilgisayardaki klasör yolu", where);
        else if (slashes is 2 or > 3) Unc(@"\\" + body, where);
        else if (body != "") Folder(slashes == 0 ? body : "/" + body.Replace('\\', '/'), slashes == 0 ? "Bağlı dosyanın adı" : "Bilgisayardaki klasör yolu", where, slashes == 0 ? Tone.Low : Tone.Medium);
    }

    private void Unc(string text, string where)
    {
        var parts = Cut(text).Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1 && parts[0] is "?" or ".")
        {
            parts = parts[1].Equals("UNC", StringComparison.OrdinalIgnoreCase) ? parts[2..] : parts[1..];
            if (parts.Length > 0 && parts[0].EndsWith(':')) { Folder(string.Join('\\', parts), "Bilgisayardaki klasör yolu", where); return; }
        }
        if (parts.Length == 0) return;
        // "ad:parola@sunucu" yazılmışsa yalnızca sunucu kalır; "sunucu@SSL" Windows'un kendi yazımıdır.
        var host = DavPort.Replace(parts[0], "");
        host = host[(host.LastIndexOf('@') + 1)..].Split(':')[0];
        if (host == "") return;
        if (!HostName.IsMatch(host)) { Unresolved("Paylaşılan klasör adresi", where); return; }
        Server(host, "Paylaşılan klasör adresi", where);
        if (parts.Length > 1) Folder($@"\\{host}\" + string.Join('\\', parts[1..]), "Ağdaki klasör yolu", where);
    }

    /// <summary>Veri bağlantısı yazısından yalnızca sunucu ve kullanıcı adını alır; parola okunmaz.</summary>
    public void Connection(string? raw, string where)
    {
        var text = Prepare(raw);
        if (text.StartsWith("ODBC;", StringComparison.OrdinalIgnoreCase) || text.StartsWith("OLEDB;", StringComparison.OrdinalIgnoreCase)) text = text[(text.IndexOf(';') + 1)..];
        if (text == "") return;
        try
        {
            var parts = new DbConnectionStringBuilder { ConnectionString = text };
            foreach (var key in new[] { "Data Source", "Server", "Address", "Addr", "Network Address" })
            {
                if (!parts.TryGetValue(key, out var value)) continue;
                var source = Plain(Clean(value?.ToString()));
                // SQL Server'da adın önünde bağlantı türü durabilir: "tcp:sunucu,1433".
                if (SqlProtocol.Match(source) is { Success: true } protocol) source = source[protocol.Length..].Trim();
                if (source.StartsWith(@"\\.\", StringComparison.Ordinal)) continue; // bu bilgisayarın kendisi
                if (IsNetwork(source) || source.Contains(":\\", StringComparison.Ordinal) || source.Contains("://", StringComparison.Ordinal)) Address(source, where);
                // Oracle yazımı "ad/parola@sunucu:1521/db" olabilir.
                else if (source[(source.LastIndexOf('@') + 1)..].Split(',', '\\', ':', '/')[0] is var host and not ("" or "." or "(local)" or "localhost" or "$Workbook$")) Server(host, "Veri tabanı sunucusu", where);
            }
            foreach (var key in new[] { "User ID", "UID", "User" })
                if (parts.TryGetValue(key, out var user)) User(user?.ToString()?.Split('/', ':')[0], where);
        }
        catch (ArgumentException)
        {
            Add(LeakKind.Servers, names.Fixed("Çözülemeyen adres"), "Veri bağlantısı", where, Tone.Medium);
        }
    }

    private static string Cut(string s) => s.IndexOf('?', s.StartsWith(@"\\?\", StringComparison.Ordinal) ? 4 : 0) is >= 0 and var q ? s[..q] : s;

    /// <summary>Yolda # olağandır ("C#"); uzantıdan sonra gelen ya da değer taşıyan # ise adres ekidir.</summary>
    private static string CutPath(string s)
    {
        s = Cut(s);
        for (var i = s.IndexOf('#'); i >= 0; i = s.IndexOf('#', i + 1))
            if (s.IndexOf('=', i) >= 0 || s.IndexOfAny(['\\', '/'], i) < 0 && s.LastIndexOf('.', i) > s.LastIndexOfAny(['\\', '/'], i)) return s[..i];
        return s;
    }

    /// <summary>Adres ekini atar ve %40 gibi yazımları çözer; iki kez kodlanmış ek de atılır.</summary>
    private static string Decode(string s, bool cut = true)
    {
        if (cut) s = s.Split('#')[0];
        for (var i = 0; i < 5; i++)
        {
            var next = Plain(Clean(Uri.UnescapeDataString(cut ? Cut(s) : s)));
            if (next == s) break;
            s = next;
        }
        return cut ? Cut(s) : s;
    }

    private static bool IsNetwork(string s) => s.Length > 2 && s[0] is '\\' or '/' && s[1] is '\\' or '/';
    private static bool IsDrive(string s) => s.Length > 2 && char.IsAsciiLetter(s[0]) && s[1] == ':' && s[2] is '\\' or '/';
}
