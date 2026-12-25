using System.Globalization;
using System.Text;

namespace Crypton.DocLeak.Core;

internal sealed record PdfName(string Value);
internal sealed record PdfRef(int No);
internal sealed record PdfWord(string Value);
internal sealed record PdfText(byte[] Bytes)
{
    // PDFDocEncoding'in Latin-1'den ayrılan bölümü (0x80-0xA0)
    private const string Special = "•†‡…—–ƒ⁄‹›−‰„“”‘’‚™ﬁﬂŁŒŠŸŽıłœšž\uFFFD€";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public override string ToString()
    {
        if (Bytes is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(Bytes, 2, Bytes.Length - 2);
        if (Bytes is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(Bytes, 2, Bytes.Length - 2);
        try { return StrictUtf8.GetString(Bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { return string.Concat(Bytes.Select(b => b is >= 0x80 and <= 0xA0 ? Special[b - 0x80] : (char)b)); }
    }
}
internal sealed class PdfDict : Dictionary<string, object?>
{
    public string? Name(string key) => (this.GetValueOrDefault(key) as PdfName)?.Value;
}

/// <summary>PDF nesnelerini okuyan küçük ayrıştırıcı. İç içelik sınırlıdır.</summary>
internal sealed class PdfSyntax(byte[] data, int position, ReadBudget budget)
{
    private const int MaxDepth = 32, MaxSteps = 1_000_000;
    private int _steps;

    /// <summary>Okunan öğe sayısı; bellekte kaplanan yerin ölçüsüdür.</summary>
    public int Steps => _steps;

    public int Position { get; private set; } = position;

    public static bool IsSpace(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool IsDelimiter(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';
    private int Peek(int ahead = 0) => Position + ahead < data.Length ? data[Position + ahead] : -1;

    public void SkipSpace()
    {
        while (Position < data.Length)
        {
            if (IsSpace(data[Position])) Position++;
            else if (data[Position] == '%') while (Position < data.Length && data[Position] is not (10 or 13)) Position++;
            else return;
        }
    }

    public object? Read(int depth = 0)
    {
        if (depth > MaxDepth || _steps >= MaxSteps) throw new LimitException();
        if ((++_steps & 1023) == 0) budget.Check();
        SkipSpace();
        switch (Peek())
        {
            case < 0: throw new InvalidDataException();
            case '/': return new PdfName(ReadName());
            case '(': return new PdfText(ReadLiteral());
            case '<' when Peek(1) == '<': return ReadDict(depth);
            case '<': return new PdfText(ReadHex());
            case '[':
                Position++;
                var list = new List<object?>();
                while (true)
                {
                    SkipSpace();
                    if (Peek() == ']') { Position++; return list; }
                    list.Add(Read(depth + 1));
                }
        }
        var word = ReadWord();
        if (word == "null") return null;
        if (int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            // "12 0 R" başka nesneye başvurudur.
            var back = Position;
            SkipSpace();
            if (Peek() is >= '0' and <= '9')
            {
                ReadWord();
                SkipSpace();
                if (Peek() == 'R' && (Peek(1) < 0 || IsSpace((byte)Peek(1)) || IsDelimiter((byte)Peek(1)))) { Position++; return new PdfRef(number); }
            }
            Position = back;
            return number;
        }
        return new PdfWord(word);
    }

    private PdfDict ReadDict(int depth)
    {
        Position += 2;
        var dict = new PdfDict();
        while (true)
        {
            SkipSpace();
            if (Peek() == '>' && Peek(1) == '>') { Position += 2; return dict; }
            if (Peek() != '/') throw new InvalidDataException();
            var key = ReadName();
            SkipSpace();
            dict[key] = Peek() == '>' ? null : Read(depth + 1);
        }
    }

    private string ReadName()
    {
        Position++;
        var sb = new StringBuilder();
        while (Position < data.Length && !IsSpace(data[Position]) && !IsDelimiter(data[Position]))
        {
            if (data[Position] == '#' && Hex(Peek(1)) is >= 0 and var a && Hex(Peek(2)) is >= 0 and var b) { sb.Append((char)(a * 16 + b)); Position += 3; }
            else sb.Append((char)data[Position++]);
        }
        return sb.ToString();
    }

    private string ReadWord()
    {
        var start = Position;
        while (Position < data.Length && !IsSpace(data[Position]) && !IsDelimiter(data[Position])) Position++;
        if (Position == start) throw new InvalidDataException();
        return Encoding.Latin1.GetString(data, start, Math.Min(64, Position - start));
    }

    private static int Hex(int c) => c switch { >= '0' and <= '9' => c - '0', >= 'a' and <= 'f' => c - 'a' + 10, >= 'A' and <= 'F' => c - 'A' + 10, _ => -1 };

    private byte[] ReadHex()
    {
        Position++;
        var result = new List<byte>();
        var high = -1;
        while (Peek() != '>')
        {
            if (Peek() < 0) throw new InvalidDataException();
            var h = Hex(data[Position++]);
            if (h < 0) continue;
            if (high < 0) high = h; else { result.Add((byte)(high * 16 + h)); high = -1; }
        }
        Position++;
        if (high >= 0) result.Add((byte)(high * 16));
        return [.. result];
    }

    private byte[] ReadLiteral()
    {
        Position++;
        var result = new List<byte>();
        var open = 1;
        while (true)
        {
            var c = Peek();
            if (c < 0) throw new InvalidDataException();
            Position++;
            if (c == '(') open++;
            else if (c == ')' && --open == 0) return [.. result];
            else if (c == '\\')
            {
                c = Peek();
                Position++;
                switch (c)
                {
                    case 'n': c = 10; break;
                    case 'r': c = 13; break;
                    case 't': c = 9; break;
                    case 'b': c = 8; break;
                    case 'f': c = 12; break;
                    case 10: continue;
                    case 13: if (Peek() == 10) Position++; continue;
                    case >= '0' and <= '7':
                        c -= '0';
                        for (var i = 0; i < 2 && Peek() is >= '0' and <= '7'; i++) c = c * 8 + data[Position++] - '0';
                        break;
                    case < 0: throw new InvalidDataException();
                }
            }
            result.Add((byte)c);
        }
    }
}
