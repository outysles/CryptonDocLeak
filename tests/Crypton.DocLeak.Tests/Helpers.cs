using System.IO.Compression;

namespace Crypton.DocLeak.Tests;

internal static class Helpers
{
    public const string Types = "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>";
    public const string Body = "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body/></w:document>";

    public static IReadOnlySet<DocType> AllTypes => Enum.GetValues<DocType>().ToHashSet();

    /// <summary>Tek dosyayı gerçek hattan geçirir.</summary>
    public static FileRow Read(string name, byte[] data) => Read([(name, data)]).Single();

    public static IReadOnlyList<FileRow> Read((string Name, byte[] Data)[] files) =>
        DocScanner.Read([.. files.Select(f => new FoundFile("Klasör", f.Name, TypeOf(f.Name), () => new MemoryStream(f.Data, writable: false), FileWalker.OldFormat(f.Name)))], null, default);

    private static DocType TypeOf(string name) => Path.GetExtension(name)[1] switch
    {
        'd' => DocType.Word,
        'x' => DocType.Excel,
        'j' => DocType.Photo,
        'p' when name.EndsWith(".pdf") => DocType.Pdf,
        _ => DocType.PowerPoint,
    };

    /// <summary>Ana parçası olan geçerli docx'e parça ekler.</summary>
    public static byte[] Docx(params (string Name, string Text)[] parts) => SampleFiles.Zip([("[Content_Types].xml", Types), ("word/document.xml", Body), .. parts]);

    public static byte[] ZipBytes(params (string Name, byte[] Data)[] parts)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
            foreach (var (name, data) in parts)
            {
                using var part = zip.CreateEntry(name).Open();
                part.Write(data);
            }
        return memory.ToArray();
    }

    public static string Rels(string type, string target) =>
        $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r\" Type=\"http://x/relationships/{type}\" Target=\"{System.Security.SecurityElement.Escape(target)}\" TargetMode=\"External\"/></Relationships>";

    public static byte[] Deflate(byte[] data)
    {
        using var memory = new MemoryStream();
        using (var z = new ZLibStream(memory, CompressionLevel.SmallestSize, true)) z.Write(data);
        return memory.ToArray();
    }

    public static byte[] Bytes(params object[] parts) => [.. parts.SelectMany(p => p is byte[] b ? b : Encoding.Latin1.GetBytes((string)p))];

    /// <summary>Gerçek ad ekranda ancak Show açılınca çıkar; testler gerçek değere buradan bakar.</summary>
    public static string Real(this TraceRow trace)
    {
        trace.Name.Show = true;
        var real = trace.Name.Display;
        trace.Name.Show = false;
        return real;
    }

    public static string[] Reals(this FileRow row, LeakKind kind) => [.. row.Traces.Where(t => t.Kind == kind).Select(t => t.Real())];
}
