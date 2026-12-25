using System.IO.Compression;
using System.Xml;

namespace Crypton.DocLeak.Core;

/// <summary>
/// PDF belge bilgileri (/Info), XMP, yorum yazarları, bağlantı adresleri ve içindeki JPEG'lerin bilgileri. Dosya baştan sona taranır;
/// böylece sonradan üzerine yazılmış ama dosyada kalmış eski bilgiler de görülür. Sayfa metnine bakılmaz.
/// </summary>
internal sealed class PdfInfoReader
{
    private const string Info = "PDF bilgileri";
    private const long MaxFile = 64L << 20;
    private const int MaxFound = 10_000, MaxObjects = 1_000_000, MaxKeptSteps = 2_000_000, MaxNameBytes = 32_000, MaxAllNameBytes = 16 << 20;
    private static readonly HashSet<string> CommentTypes = ["Text", "FreeText", "Highlight", "Underline", "StrikeOut", "Squiggly", "Ink", "Line", "Square", "Circle", "Polygon", "PolyLine", "Stamp", "Caret", "FileAttachment", "Redact"];

    private sealed record Part(PdfDict Dict, int Start, int Length);

    private readonly byte[] _data;
    private readonly LeakRules _rules;
    private readonly ReadBudget _budget;
    private readonly Dictionary<int, List<(byte[] Data, int Position)>> _objects = [];
    private readonly List<PdfDict> _trailers = [];
    private readonly List<Part> _packs = [], _metadata = [], _photos = [];
    private readonly List<object?> _commentAuthors = [];
    private readonly List<(object? Value, string Where)> _addresses = [];
    private int _end; // okunan son nesnenin bittiği yer
    private int _keptSteps, _places, _nameBytes;

    private PdfInfoReader(byte[] data, LeakRules rules, ReadBudget budget) => (_data, _rules, _budget) = (data, rules, budget);

    public static void Read(Stream file, LeakRules rules, ReadBudget budget)
    {
        using var guarded = new GuardedStream(file, budget, long.MaxValue, MaxFile);
        new PdfInfoReader(guarded.ReadAll(), rules, budget).Read();
    }

    private void Read()
    {
        if (_data.AsSpan(0, Math.Min(1024, _data.Length)).IndexOf("%PDF-"u8) < 0) throw new InvalidDataException();
        FindObjects();
        if (_objects.Count == 0) throw new InvalidDataException();
        if (_trailers.Any(t => t.GetValueOrDefault("Encrypt") != null)) throw new EncryptedException();
        // Son nesneden sonra bitiş kaydı yoksa dosya yarımdır. Web için düzenlenmiş PDF'de baştaki kayıt bunu göstermez.
        if (_trailers.Count == 0 || _data.AsSpan().LastIndexOf("startxref"u8) < _end) _rules.Incomplete(FileProblem.Partial);

        foreach (var pack in _packs) Guard(() => ReadPack(pack));
        foreach (var info in _trailers.Select(t => t.GetValueOrDefault("Info")).Where(i => i != null).Distinct()) Guard(() => ReadInfo(info!));
        foreach (var part in _metadata) Guard(() =>
        {
            using var xmp = new MemoryStream(Open(part));
            XmpReader.Read(xmp, _rules, _budget, Info);
        });
        foreach (var part in _photos) Guard(() =>
        {
            using var photo = new MemoryStream(Open(part));
            ExifReader.Read(photo, _rules, _budget, "Belgedeki fotoğraf");
        });
        foreach (var author in _commentAuthors) Guard(() => { foreach (var text in Resolve(author)) _rules.Person(text, "Yorum yazan kişi", "PDF yorumları"); });
        foreach (var (value, where) in _addresses) Guard(() => { foreach (var text in Resolve(value)) _rules.Text(text, where); });
    }

    /// <summary>Bir parça bozuksa ya da çok büyükse diğerlerine bakmayı sürdürür.</summary>
    private void Guard(Action read)
    {
        try { _budget.Check(); read(); }
        catch (LimitException) when (!_budget.IsExhausted) { _rules.Incomplete(FileProblem.Limited); }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or IOException) { _rules.Incomplete(FileProblem.Partial); }
    }

    private void FindObjects()
    {
        int position = 0, trailer = Next("trailer"u8, 0);
        while (true)
        {
            _budget.Check();
            if (_places >= MaxObjects) { _rules.Incomplete(FileProblem.Limited); return; }
            var obj = Next("obj"u8, position);
            while (trailer >= 0 && (obj < 0 || trailer < obj))
            {
                if (trailer >= position) Guard(() => { var syntax = new PdfSyntax(_data, trailer + 7, _budget); if (syntax.Read() is PdfDict t) { Keep(syntax); _trailers.Add(t); } });
                trailer = Next("trailer"u8, trailer + 7);
            }
            if (obj < 0) return;
            position = obj + 3;
            if (Number(obj) is not { } no) continue;
            Guard(() => position = ReadObject(no, position));
            _end = position;
        }
    }

    private int Next(ReadOnlySpan<byte> word, int from)
    {
        var i = from >= _data.Length ? -1 : _data.AsSpan(from).IndexOf(word);
        return i < 0 ? -1 : from + i;
    }

    /// <summary>"12 0 obj" yazısında obj'den geriye giderek 12'yi okur.</summary>
    private int? Number(int at)
    {
        var end = at;
        int Back(Func<byte, bool> match) { var start = end; while (end > 0 && start - end < 12 && match(_data[end - 1])) end--; return start - end; }
        static bool Digit(byte b) => b is >= (byte)'0' and <= (byte)'9';
        if (Back(PdfSyntax.IsSpace) == 0 || Back(Digit) == 0 || Back(PdfSyntax.IsSpace) == 0) return null;
        var last = end;
        return Back(Digit) > 0 && int.TryParse(_data.AsSpan(end, last - end), out var no) ? no : null;
    }

    private int ReadObject(int no, int start)
    {
        Remember(no, _data, start);
        var syntax = new PdfSyntax(_data, start, _budget);
        var value = syntax.Read();
        Inspect(value);
        if (value is not PdfDict dict) return syntax.Position;
        syntax.SkipSpace();
        var position = syntax.Position;
        if (!_data.AsSpan(position).StartsWith("stream"u8)) return position;

        Keep(syntax);
        position += 6;
        if (position < _data.Length && _data[position] == 13) position++;
        if (position < _data.Length && _data[position] == 10) position++;
        int length, next;
        // Yazan uzunluğa ancak ardından gerçekten endstream geliyorsa güvenilir.
        if (dict.GetValueOrDefault("Length") is int declared && declared <= _data.Length - position && _data.AsSpan(position + declared, Math.Min(12, _data.Length - position - declared)).IndexOf("endstream"u8) >= 0)
            (length, next) = (declared, position + declared + 9);
        else
        {
            var end = Next("endstream"u8, position);
            if (end < 0) { _rules.Incomplete(FileProblem.Partial); end = _data.Length; }
            (length, next) = (end - position, Math.Min(_data.Length, end + 9));
        }
        var part = new Part(dict, position, length);
        switch (dict.Name("Type"))
        {
            case "XRef": _trailers.Add(dict); break;
            case "ObjStm": _packs.Add(part); break;
            case "EmbeddedFile": _rules.Incomplete(FileProblem.Embedded); break;
            default:
                if (dict.Name("Type") == "Metadata" || dict.Name("Subtype") == "XML") _metadata.Add(part);
                else if (dict.Name("Subtype") == "Image" && Filters(dict).LastOrDefault("") is null or "DCTDecode" or "DCT") _photos.Add(part);
                break;
        }
        return next;
    }

    /// <summary>Bellekte tutulan sözlüklerin toplam boyutunu sınırlar.</summary>
    private void Keep(PdfSyntax syntax)
    {
        if ((_keptSteps += syntax.Steps) > MaxKeptSteps) throw new LimitException();
    }

    private void Remember(int no, byte[] data, int position)
    {
        if (++_places > MaxObjects) throw new LimitException();
        if (!_objects.TryGetValue(no, out var places)) _objects[no] = places = [];
        places.Add((data, position));
    }

    /// <summary>Yorumlar ve bağlantılar ayrı nesne olmak zorunda değildir; sayfa sözlüğünün içinde de durabilir.</summary>
    private void Inspect(object? value)
    {
        if (value is List<object?> list) foreach (var item in list) Inspect(item);
        if (value is not PdfDict dict) return;
        _budget.Check();
        if (dict.Name("Subtype") is { } type && CommentTypes.Contains(type)) KeepName(dict.GetValueOrDefault("T"), author => _commentAuthors.Add(author));
        if (dict.GetValueOrDefault("EF") != null) _rules.Incomplete(FileProblem.Embedded); // ekin kendisinde Type yazmayabilir
        if ((dict.GetValueOrDefault("UF") ?? dict.GetValueOrDefault("F")) is var file && (file is PdfText || dict.Name("Type") is "Filespec" or "F")) KeepName(file, name => _addresses.Add((name, "Bağlı dosya")));
        KeepName(dict.GetValueOrDefault("URI"), link => _addresses.Add((link, "Köprü")));
        foreach (var item in dict.Values) Inspect(item);
    }

    /// <summary>Sonra okunacak ad ve adreslerin sayısını ve bellekteki toplam boyutunu sınırlar.</summary>
    private void KeepName(object? name, Action<object> keep)
    {
        if (name is not (PdfText or PdfRef)) return;
        var size = (name as PdfText)?.Bytes.Length ?? 0;
        if (size > MaxNameBytes || _nameBytes + size > MaxAllNameBytes || _commentAuthors.Count + _addresses.Count >= MaxFound) { _rules.Incomplete(FileProblem.Limited); return; }
        _nameBytes += size;
        keep(name);
    }

    /// <summary>ObjStm: sıkıştırılmış bir bölümün içindeki nesneler.</summary>
    private void ReadPack(Part pack)
    {
        var data = Open(pack);
        if (pack.Dict.GetValueOrDefault("N") is not int count || pack.Dict.GetValueOrDefault("First") is not int first || count < 0 || first < 0 || first > data.Length) throw new InvalidDataException();
        var head = new PdfSyntax(data, 0, _budget);
        for (var i = 0; i < count; i++)
        {
            _budget.Check(); // bütün nesneler aynı uzun yeri gösterebilir
            if (head.Read() is not int no || head.Read() is not int offset || offset < 0 || offset > data.Length - first) throw new InvalidDataException();
            Remember(no, data, first + offset);
            Inspect(new PdfSyntax(data, first + offset, _budget).Read());
        }
    }

    private static List<string?> Filters(PdfDict dict) => dict.GetValueOrDefault("Filter") switch
    {
        null => [],
        PdfName one => [one.Value],
        List<object?> many => [.. many.Select(f => (f as PdfName)?.Value)],
        _ => [null],
    };

    private byte[] Open(Part part)
    {
        var data = _data[part.Start..(part.Start + part.Length)];
        foreach (var filter in Filters(part.Dict))
        {
            switch (filter)
            {
                case "FlateDecode" or "Fl":
                    var parms = part.Dict.GetValueOrDefault("DecodeParms");
                    if ((parms as List<object?> ?? [parms]).Any(p => p is PdfRef || p is PdfDict d && d.GetValueOrDefault("Predictor") is not (null or 1))) throw new InvalidDataException();
                    using (var opened = new GuardedStream(new ZLibStream(new MemoryStream(data), CompressionMode.Decompress), _budget, data.Length)) data = opened.ReadAll();
                    break;
                case "ASCII85Decode" or "A85": data = Ascii85(data); break;
                case "DCTDecode" or "DCT": return data; // JPEG'in kendisi
                default: throw new InvalidDataException();
            }
        }
        return data;
    }

    private byte[] Ascii85(byte[] data)
    {
        var result = new List<byte>(data.Length * 4 / 5);
        ulong group = 0;
        var count = 0;
        void Flush(int bytes)
        {
            _budget.Take(bytes);
            if (result.Count > ReadBudget.MaxPartBytes) throw new LimitException(); // tek "z" dört bayt açılır
            if (group > uint.MaxValue) throw new InvalidDataException();
            for (var i = 0; i < bytes; i++) result.Add((byte)(group >> (24 - 8 * i)));
            (group, count) = (0, 0);
        }
        foreach (var b in data)
        {
            if (b == '~') break;
            if (PdfSyntax.IsSpace(b)) continue;
            if (b == 'z' && count == 0) { Flush(4); continue; }
            if (b is < (byte)'!' or > (byte)'u') throw new InvalidDataException();
            group = group * 85 + b - '!';
            if (++count == 5) Flush(4);
        }
        if (count == 0) return [.. result];
        var left = count - 1;
        for (; count < 5; count++) group = group * 85 + 84;
        Flush(left);
        return [.. result];
    }

    private void ReadInfo(object info)
    {
        if (info is PdfDict direct) { ReadInfo(direct); return; }
        if (info is not PdfRef reference || !_objects.TryGetValue(reference.No, out var places)) throw new InvalidDataException();
        var found = false;
        foreach (var (data, position) in places)
        {
            _budget.Check();
            if (new PdfSyntax(data, position, _budget).Read() is not PdfDict dict) continue;
            found = true;
            ReadInfo(dict);
        }
        if (!found) throw new InvalidDataException();
    }

    private void ReadInfo(PdfDict info)
    {
        foreach (var (key, value) in info)
        {
            _budget.Check();
            foreach (var text in Resolve(value))
                switch (key)
                {
                    case "Author": _rules.Person(text, "Yazar", Info); break;
                    case "Creator" or "Producer": _rules.Program(text, Info); break;
                    case "Company": _rules.Company(text, Info); break;
                    case "Manager": _rules.Person(text, "Yönetici alanı", Info); break;
                    default: _rules.Text(text, Info); break;
                }
        }
    }

    /// <summary>Değer ayrı nesnedeyse dosyada kalmış eski hâlleri de döner.</summary>
    private IEnumerable<string> Resolve(object? value)
    {
        if (value is PdfText direct) yield return direct.ToString();
        if (value is not PdfRef reference) yield break;
        if (!_objects.TryGetValue(reference.No, out var places)) throw new InvalidDataException();
        foreach (var (data, position) in places)
        {
            _budget.Check();
            var target = new PdfSyntax(data, position, _budget).Read();
            if (target is PdfRef) throw new InvalidDataException();
            if (target is PdfText text) yield return text.ToString();
        }
    }
}
