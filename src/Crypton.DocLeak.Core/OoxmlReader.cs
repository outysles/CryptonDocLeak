using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Crypton.DocLeak.Core;

/// <summary>Yeni tür Office dosyası: zip içindeki XML parçaları. Zip diske açılmaz, her şey bellekte okunur.</summary>
internal static class OoxmlReader
{
    private const string Properties = "Belge özellikleri", Comments = "Yorumlar", Changes = "Değişiklik izleme", Body = "Belge metni";
    private const int MaxDepth = 2, MaxField = 32_000;
    private const long MaxEmbedded = 32L << 20;
    private static readonly HashSet<string> OfficeExtensions = [".docx", ".docm", ".dotx", ".dotm", ".xlsx", ".xlsm", ".xltx", ".xltm", ".pptx", ".pptm", ".potx", ".potm", ".ppsx", ".ppsm", ".sldx"];
    // İçine bakılmayan ama Office dosyasında olağan sayılan resim, ses ve yazı tipi parçaları.
    private static readonly HashSet<string> Media = [".png", ".gif", ".bmp", ".dib", ".emf", ".wmf", ".tif", ".tiff", ".svg", ".wdp", ".webp", ".ico", ".odttf", ".fntdata", ".mp3", ".mp4", ".m4a", ".m4v", ".mov", ".wav", ".wma", ".wmv", ".avi"];

    public static void Read(Stream file, LeakRules rules, ReadBudget budget, int depth = 0)
    {
        var guarded = new GuardedStream(file, budget, long.MaxValue, ReadBudget.MaxDirectoryBytes);
        using var zip = new ZipArchive(guarded, ZipArchiveMode.Read, leaveOpen: true);
        var entries = zip.Entries; // dizin burada okunur ve sayılır
        guarded.CountOnlyTime = true;
        if (entries.Count > ReadBudget.MaxEntries) throw new LimitException();
        if (!entries.Any(e => Name(e).Equals("[content_types].xml", StringComparison.Ordinal))) throw new InvalidDataException();

        var hasMain = false;
        // Küçük ve en çok bilgi taşıyan parçalar önce: büyük bir parça sınırı doldurursa bunlar okunmuş olur.
        foreach (var entry in entries.OrderBy(e => Name(e) is var n && (n.StartsWith("docprops/", StringComparison.Ordinal) || n.EndsWith(".rels", StringComparison.Ordinal)) ? 0 : 1))
        {
            budget.Check();
            var name = Name(entry);
            if (name.EndsWith('/')) continue;
            try
            {
                hasMain |= ReadEntry(entry, name, rules, budget, depth);
            }
            catch (LimitException)
            {
                rules.Incomplete(FileProblem.Limited);
                if (budget.IsExhausted) return;
            }
            catch (Exception ex) when (ex is XmlException or InvalidDataException or IOException or NotSupportedException)
            {
                rules.Incomplete(FileProblem.Partial);
            }
        }
        if (!hasMain) rules.Incomplete(FileProblem.Partial);
    }

    private static string Name(ZipArchiveEntry entry) => entry.FullName.Replace('\\', '/').TrimStart('/').ToLowerInvariant();

    /// <returns>Belgenin ana parçası mı?</returns>
    private static bool ReadEntry(ZipArchiveEntry entry, string name, LeakRules rules, ReadBudget budget, int depth)
    {
        GuardedStream Open(long max = ReadBudget.MaxPartBytes) => new(entry.Open(), budget, entry.CompressedLength, max);
        var extension = Path.GetExtension(name);
        if (extension is ".xml" or ".rels" or ".vml" or ".psmdcp")
        {
            using var part = Open();
            return ReadXml(part, name, rules, budget);
        }
        if (extension is ".jpg" or ".jpeg" or ".jpe" or ".jfif" || Media.Contains(extension) && IsJpeg())
        {
            using var part = Open();
            ExifReader.Read(part, rules, budget, "Belgedeki fotoğraf");
        }
        else if (OfficeExtensions.Contains(extension))
        {
            if (depth >= MaxDepth) { rules.Incomplete(FileProblem.Embedded); return false; }
            using var part = Open(MaxEmbedded);
            using var copy = new MemoryStream(part.ReadAll(), writable: false);
            Read(copy, rules, budget, depth + 1);
        }
        else if (name.Contains("printersettings", StringComparison.Ordinal))
        {
            // Yazdırma ayarının başında yazıcı adı durur; ağ yazıcısında bu \\sunucu\yazıcı olur.
            using var part = Open();
            var head = new byte[64];
            var printer = Encoding.Unicode.GetString(head, 0, part.ReadAtLeast(head, head.Length, throwOnEndOfStream: false)).Split('\0')[0];
            if (head[0] == '<' && head[1] != 0) rules.Incomplete(FileProblem.Partial); // Mac'in ayarı başka biçimdedir
            if (printer.StartsWith(@"\\", StringComparison.Ordinal)) rules.Address(printer, "Yazdırma ayarları");
        }
        else if (extension == ".bin" || name.Contains("/embeddings/", StringComparison.Ordinal)) rules.Incomplete(FileProblem.Embedded);
        else if (!Media.Contains(extension)) rules.Incomplete(FileProblem.Partial);
        return false;

        // Uzantısı .png olan parça aslında JPEG olabilir.
        bool IsJpeg()
        {
            using var part = Open();
            var head = new byte[3];
            return part.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length && head is [0xFF, 0xD8, 0xFF];
        }
    }

    private static bool ReadXml(Stream part, string name, LeakRules rules, ReadBudget budget)
    {
        using var xml = SafeXml.Open(part, budget);
        xml.MoveToContent();
        var root = xml.LocalName;
        if (name.StartsWith("customxml/", StringComparison.Ordinal))
        {
            // Power Query sorguları (sunucu ve dosya yolları) burada paketlenmiş durur; içini açmıyoruz.
            if (root == "DataMashup") rules.Incomplete(FileProblem.Partial);
            else ReadCustom(xml, rules);
            return false;
        }
        switch (root)
        {
            case "coreProperties": ReadCore(xml, rules); break;
            case "Properties": ReadProperties(xml, rules); break;
            case "Relationships": ReadRelationships(xml, rules); break;
            case "document" or "hdr" or "ftr" or "footnotes" or "endnotes" or "comments" or "glossaryDocument" or "styles" or "numbering": ReadWord(xml, rules); break;
            case "cmAuthorLst" or "authorLst" or "personList" or "people": ReadAuthors(xml, rules); break;
            case "workbook": ReadWorkbook(xml, rules); break;
            case "headers" or "revisions" or "users": ReadRevisions(xml, rules); break;
            case "connections" or "settings": ReadConnections(xml, rules); break;
            case "sld" or "sldMaster" or "sldLayout" or "notes" or "notesMaster" or "wsDr": ReadDrawings(xml, rules); break;
            case "pivotCacheDefinition": rules.Person(xml.GetAttribute("refreshedBy"), "Özet tabloyu yenileyen kişi", "Özet tablo"); break;
        }
        return root is "document" or "workbook" or "presentation";
    }

    /// <summary>Kök dahil bütün öğeleri ve metinleri dolaşır.</summary>
    private static void Walk(XmlReader xml, Action? element, Action<string>? text = null)
    {
        var name = "";
        do
        {
            if (xml.NodeType == XmlNodeType.Element) { name = xml.LocalName; element?.Invoke(); }
            else if (text != null && xml.NodeType is XmlNodeType.Text or XmlNodeType.CDATA) text!(name);
        } while (xml.Read());
    }

    private static void ReadCore(XmlReader xml, LeakRules rules) => Walk(xml, null, name =>
    {
        if (name == "creator") rules.Person(xml.Value, "Yazar", Properties);
        else if (name == "lastModifiedBy") rules.Person(xml.Value, "Son kaydeden", Properties);
        else rules.Text(xml.Value, Properties);
    });

    /// <summary>app.xml ve custom.xml aynı kök adını kullanır.</summary>
    private static void ReadProperties(XmlReader xml, LeakRules rules)
    {
        string application = "", version = "";
        Walk(xml, null, name =>
        {
            switch (name)
            {
                case "Application": application = LeakRules.Clean(xml.Value); break;
                case "AppVersion": version = LeakRules.Clean(xml.Value); break;
                case "Company": rules.Company(xml.Value, Properties); break;
                case "Manager": rules.Person(xml.Value, "Yönetici alanı", Properties); break;
                case "Template": rules.Template(xml.Value, Properties); break;
                case "HyperlinkBase": rules.Address(xml.Value, Properties); break;
                default: rules.Text(xml.Value, Properties); break;
            }
        });
        rules.OfficeVersion(application, version, Properties);
    }

    private static void ReadRelationships(XmlReader xml, LeakRules rules) => Walk(xml, () =>
    {
        if (xml.LocalName != "Relationship" || !"External".Equals(xml.GetAttribute("TargetMode"), StringComparison.OrdinalIgnoreCase)) return;
        var type = xml.GetAttribute("Type") ?? "";
        type = type[(type.LastIndexOf('/') + 1)..];
        var where = type switch { "attachedTemplate" => "Şablon bağlantısı", "hyperlink" => "Köprü", "image" => "Bağlı resim", _ => "Dış bağlantı" };
        rules.Address(xml.GetAttribute("Target"), where, isLink: type == "hyperlink");
    });

    private static void ReadWord(XmlReader xml, LeakRules rules)
    {
        var inExcelAuthors = false;
        var field = new StringBuilder(); // alan kodu birkaç parçaya bölünmüş olabilir
        Walk(xml, () =>
        {
            var name = xml.LocalName;
            if (name == "fldChar") EndField();
            else if (name == "fldSimple") { AddField(xml.GetAttribute("instr", xml.NamespaceURI)); EndField(); }
            inExcelAuthors = name == "author";
            if (name is "docPr" or "cNvPr") rules.Text(xml.GetAttribute("descr"), "Resim açıklaması");
            if (!xml.HasAttributes || xml.GetAttribute("author", xml.NamespaceURI) is not { } author) return;
            if (name == "comment") rules.Person(author, "Yorum yazan kişi", Comments);
            else rules.Person(author, "Değişiklik yapan kişi", Changes);
        }, name =>
        {
            if (inExcelAuthors) rules.Person(xml.Value, "Yorum yazan kişi", Comments);
            else if (name == "instrText") AddField(xml.Value);
            else if (name is "delText" or "delInstrText" && !string.IsNullOrWhiteSpace(xml.Value)) rules.DeletedText(Body);
        });
        EndField();

        // Kapanmayan alan kodu milyonlarca parçayla belleği doldurmasın.
        void AddField(string? code)
        {
            if (field.Length + (code?.Length ?? 0) > MaxField) rules.Incomplete(FileProblem.Limited);
            else field.Append(code);
        }

        // Bağlı tablo ve resim alanlarında dosya yolu çift ters çizgiyle yazılır.
        void EndField()
        {
            var code = field.ToString();
            field.Clear();
            rules.Text(code.Contains(@":\\") || code.Contains(@"\\\\") ? code.Replace(@"\\", @"\") : code, "Alan kodu");
        }
    }

    private static void ReadAuthors(XmlReader xml, LeakRules rules) => Walk(xml, () =>
    {
        switch (xml.LocalName)
        {
            case "cmAuthor" or "author": rules.Person(xml.GetAttribute("name"), "Yorum yazan kişi", Comments); break;
            case "person": rules.Person(xml.GetAttribute("displayName") ?? xml.GetAttribute("author", xml.NamespaceURI), "Yorum yazan kişi", Comments); break;
        }
        rules.Text(xml.GetAttribute("userId") ?? xml.GetAttribute("userId", xml.NamespaceURI), Comments);
    });

    private static void ReadWorkbook(XmlReader xml, LeakRules rules) => Walk(xml, () =>
    {
        if (xml.LocalName == "absPath") rules.Address(xml.GetAttribute("url"), "Çalışma kitabı ayarları");
        else if (xml.LocalName == "fileSharing") rules.Person(xml.GetAttribute("userName"), "Dosyayı koruyan kişi", "Çalışma kitabı ayarları");
    });

    /// <summary>Paylaşılan Excel dosyasının değişiklik geçmişi. Eski hücre değerinin kendisi okunmaz.</summary>
    private static void ReadRevisions(XmlReader xml, LeakRules rules) => Walk(xml, () =>
    {
        if (xml.LocalName == "header") rules.Person(xml.GetAttribute("userName"), "Değişiklik yapan kişi", Changes);
        else if (xml.LocalName == "userInfo") rules.Person(xml.GetAttribute("name"), "Dosyayı açan kişi", Changes);
        else if (xml.LocalName is "oc" or "rrc") rules.DeletedText("Değişiklik geçmişi");
    });

    /// <summary>Excel veri bağlantıları ve Word adres mektup birleştirme ayarı.</summary>
    private static void ReadConnections(XmlReader xml, LeakRules rules) => Walk(xml, () =>
    {
        const string where = "Veri bağlantısı";
        switch (xml.LocalName)
        {
            case "dbPr": rules.Connection(xml.GetAttribute("connection"), where); break;
            case "connectString": rules.Connection(xml.GetAttribute("val", xml.NamespaceURI), where); break;
            case "docVar": rules.Text(xml.GetAttribute("val", xml.NamespaceURI), "Belge ayarları"); break;
            case "webPr": rules.Address(xml.GetAttribute("url"), where); break;
            case "connection" or "textPr":
                rules.Address(xml.GetAttribute("sourceFile"), where);
                rules.Address(xml.GetAttribute("odcFile"), where);
                break;
        }
    });

    private static void ReadDrawings(XmlReader xml, LeakRules rules) => Walk(xml, () =>
    {
        if (xml.LocalName == "cNvPr") rules.Text(xml.GetAttribute("descr"), "Resim açıklaması");
    });

    private static void ReadCustom(XmlReader xml, LeakRules rules) => Walk(xml, () =>
    {
        while (xml.MoveToNextAttribute())
            if (xml.Prefix != "xmlns" && xml.LocalName != "xmlns") rules.Text(xml.Value, "Özel belge alanları");
        xml.MoveToElement();
    }, _ => rules.Text(xml.Value, "Özel belge alanları"));
}
