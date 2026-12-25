using System.Buffers.Binary;
using System.Text;
using System.Xml;

namespace Crypton.DocLeak.Core;

/// <summary>JPEG başındaki bilgi bölümleri: EXIF, XMP ve IPTC yazar alanı. Resmin kendisine bakılmaz.</summary>
internal static class ExifReader
{
    private const string Where = "Fotoğraf bilgileri";
    private const int MaxTiffEntries = 1000;

    public static void Read(Stream stream, LeakRules rules, ReadBudget budget, string where = Where)
    {
        if (stream.ReadByte() != 0xFF || stream.ReadByte() != 0xD8) throw new InvalidDataException();
        var extended = new SortedDictionary<uint, byte[]>();
        while (true)
        {
            budget.Check();
            int marker;
            if (stream.ReadByte() != 0xFF) { rules.Incomplete(FileProblem.Partial); break; }
            while ((marker = stream.ReadByte()) == 0xFF) budget.Check();
            if (marker < 0) { rules.Incomplete(FileProblem.Partial); break; }
            if (marker is 0xDA or 0xD9) break; // resim verisi başladı ya da dosya bitti
            if (marker is 0x01 or (>= 0xD0 and <= 0xD7)) continue;
            var size = (stream.ReadByte() << 8) | stream.ReadByte();
            var data = new byte[Math.Max(0, size - 2)];
            if (size < 2 || stream.ReadAtLeast(data, data.Length, throwOnEndOfStream: false) < data.Length) { rules.Incomplete(FileProblem.Partial); break; }
            budget.Take(data.Length);
            try { Segment(marker, data); }
            catch (Exception ex) when (ex is XmlException or InvalidDataException) { rules.Incomplete(FileProblem.Partial); }
        }
        if (extended.Count == 0) return;
        try
        {
            using var joined = new MemoryStream(extended.Values.SelectMany(v => v).ToArray());
            XmpReader.Read(joined, rules, budget, where);
        }
        catch (XmlException) { rules.Incomplete(FileProblem.Partial); }

        void Segment(int marker, byte[] data)
        {
            var xmp = "http://ns.adobe.com/xap/1.0/\0"u8;
            var more = "http://ns.adobe.com/xmp/extension/\0"u8;
            if (marker == 0xE1 && data.Length > 6 && data.AsSpan().StartsWith("Exif\0"u8)) Tiff(data.AsSpan(6), rules, budget, where);
            else if (marker == 0xE1 && data.AsSpan().StartsWith(xmp))
            {
                using var part = new MemoryStream(data, xmp.Length, data.Length - xmp.Length);
                XmpReader.Read(part, rules, budget, where);
            }
            else if (marker == 0xE1 && data.AsSpan().StartsWith(more) && data.Length > more.Length + 40)
                extended[BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(more.Length + 36))] = data[(more.Length + 40)..];
            else if (marker == 0xED) Iptc(data, rules, where);
            else if (marker == 0xFE) rules.Text(Encoding.UTF8.GetString(data), where);
        }
    }

    private static void Tiff(ReadOnlySpan<byte> t, LeakRules rules, ReadBudget budget, string where)
    {
        if (t.Length < 8) throw new InvalidDataException();
        var little = t[0] == 'I';
        if (!(t[0] == t[1] && t[0] is (byte)'I' or (byte)'M')) throw new InvalidDataException();
        string make = "", model = "";
        Directory(t, U32(t, 4), 0);
        rules.Device(model.StartsWith(make, StringComparison.OrdinalIgnoreCase) ? model : make + " " + model, where);

        ushort U16(ReadOnlySpan<byte> s, long at) => at < 0 || at + 2 > s.Length ? throw new InvalidDataException() : little ? BinaryPrimitives.ReadUInt16LittleEndian(s[(int)at..]) : BinaryPrimitives.ReadUInt16BigEndian(s[(int)at..]);
        uint U32(ReadOnlySpan<byte> s, long at) => at < 0 || at + 4 > s.Length ? throw new InvalidDataException() : little ? BinaryPrimitives.ReadUInt32LittleEndian(s[(int)at..]) : BinaryPrimitives.ReadUInt32BigEndian(s[(int)at..]);

        // level: 0 ana dizin, 1 EXIF dizini, 2 konum dizini. Daha derine inilmez, sonraki dizin (küçük resim) izlenmez.
        void Directory(ReadOnlySpan<byte> s, uint at, int level)
        {
            int count = U16(s, at), position = 0;
            if (count > MaxTiffEntries) throw new LimitException();
            for (var i = 0; i < count; i++)
            {
                budget.Check(); // bütün alanlar aynı uzun metni gösterebilir
                var e = (long)at + 2 + i * 12;
                var tag = U16(s, e);
                var unit = U16(s, e + 2) switch { 3 or 8 => 2, 4 or 9 or 11 => 4, 5 or 10 or 12 => 8, _ => 1 };
                var length = (long)U32(s, e + 4) * unit;
                var start = length <= 4 ? e + 8 : U32(s, e + 8);
                if (length > s.Length || start + length > s.Length)
                {
                    rules.Incomplete(FileProblem.Partial);
                    continue;
                }
                var value = s.Slice((int)start, (int)length);
                if (level == 2)
                {
                    // Yalnızca enlem ve boylam alanının dolu olup olmadığına bakılır; değer hesaplanmaz.
                    if (tag is 2 or 4 && value.ContainsAnyExcept((byte)0)) position++;
                    continue;
                }
                switch (tag)
                {
                    case 0x010F: make = LeakRules.Clean(Text(value)); break;
                    case 0x0110: model = LeakRules.Clean(Text(value)); break;
                    case 0x0131: rules.Program(Text(value), where); break;
                    case 0x013B: rules.Person(Text(value), "Fotoğrafı çeken kişi", where); break;
                    case 0x9C9D: rules.Person(Encoding.Unicode.GetString(value).TrimEnd('\0'), "Fotoğrafı çeken kişi", where); break;
                    case 0xA430: rules.Person(Text(value), "Cihazın sahibi", where); break;
                    case 0xA431 or 0xA435: rules.Serial(Text(value), where); break;
                    case 0x010E or 0x8298: rules.Text(Text(value), where); break;
                    case 0x9286: if (value.Length > 8) rules.Text(value.StartsWith("UNICODE\0"u8) ? (little ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(value[8..]) : Text(value[8..]), where); break;
                    case 0x9C9B or 0x9C9C or 0x9C9E or 0x9C9F: rules.Text(Encoding.Unicode.GetString(value), where); break;
                    case 0x8769 when level == 0: Directory(s, U32(s, e + 8), 1); break;
                    case 0x8825 when level == 0: Directory(s, U32(s, e + 8), 2); break;
                }
            }
            if (position == 2) rules.Location(where);
        }
    }

    private static string Text(ReadOnlySpan<byte> value)
    {
        var end = value.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? value : value[..end]);
    }

    /// <summary>Photoshop bölümündeki yazar (80) ve açıklamayı yazan (122) alanları.</summary>
    private static void Iptc(ReadOnlySpan<byte> s, LeakRules rules, string where)
    {
        var start = s.IndexOf("8BIM\u0004\u0004"u8);
        if (start < 0) return;
        s = s[(start + 6)..];
        while (s.IndexOf([(byte)0x1C, (byte)2]) is >= 0 and var at && at + 5 <= s.Length)
        {
            int tag = s[at + 2], length = (s[at + 3] << 8) | s[at + 4];
            s = s[(at + 5)..];
            if (length > s.Length) { rules.Incomplete(FileProblem.Partial); return; }
            if (tag is 80 or 122) rules.Person(Encoding.UTF8.GetString(s[..length]), "Fotoğrafı çeken kişi", where);
            s = s[length..];
        }
    }
}
