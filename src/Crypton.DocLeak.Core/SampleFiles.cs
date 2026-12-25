using System.Buffers.Binary;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Crypton.DocLeak.Core;

/// <summary>Örnek verinin küçük belgeleri. Diske yazılmaz, bellekte üretilir ve gerçek okuyuculardan geçer.</summary>
internal static class SampleFiles
{
    public sealed record Doc
    {
        public string? Author { get; init; }
        public string? Keywords { get; init; }
        public string? Commenter { get; init; }
        public string? SavedIn { get; init; }
        public string? Link { get; init; }
        public string? Template { get; init; }
        public string Version { get; init; } = "16.0300";
        public bool HasDeletedText { get; init; }
    }

    private static string X(string? s) => SecurityElement.Escape(s ?? "");

    public static byte[] Zip(params (string Name, string Text)[] parts)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in parts)
            {
                using var part = zip.CreateEntry(name).Open();
                part.Write(Encoding.UTF8.GetBytes(text));
            }
        return memory.ToArray();
    }

    private static List<(string, string)> Common(Doc d) =>
    [
        ("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>"),
        ("docProps/core.xml", "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">" +
            $"<dc:creator>{X(d.Author)}</dc:creator><cp:lastModifiedBy>{X(d.Author)}</cp:lastModifiedBy><cp:keywords>{X(d.Keywords)}</cp:keywords></cp:coreProperties>"),
        ("docProps/app.xml", $"<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Template>Normal.dotm</Template><Application>Microsoft Office</Application><AppVersion>{X(d.Version)}</AppVersion></Properties>"),
    ];

    private static string Relation(string type, string target) =>
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        $"<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/{type}\" Target=\"{X(target)}\" TargetMode=\"External\"/></Relationships>";

    public static byte[] Word(Doc d)
    {
        const string ns = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";
        var parts = Common(d);
        var deleted = d.HasDeletedText ? $"<w:p><w:del w:id=\"1\" w:author=\"{X(d.Author)}\"><w:r><w:delText>eski fiyat</w:delText></w:r></w:del></w:p>" : "";
        parts.Add(("word/document.xml", $"<w:document {ns}><w:body><w:p><w:r><w:t>Örnek metin</w:t></w:r></w:p>{deleted}</w:body></w:document>"));
        if (d.Commenter != null) parts.Add(("word/comments.xml", $"<w:comments {ns}><w:comment w:id=\"0\" w:author=\"{X(d.Commenter)}\"/></w:comments>"));
        if (d.Template != null) parts.Add(("word/_rels/settings.xml.rels", Relation("attachedTemplate", d.Template)));
        return Zip([.. parts]);
    }

    public static byte[] Excel(Doc d)
    {
        var parts = Common(d);
        var path = d.SavedIn == null ? "" : $"<x15ac:absPath xmlns:x15ac=\"http://schemas.microsoft.com/office/spreadsheetml/2010/11/ac\" url=\"{X(d.SavedIn)}\"/>";
        parts.Add(("xl/workbook.xml", $"<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">{path}<sheets/></workbook>"));
        if (d.Link != null) parts.Add(("xl/externalLinks/_rels/externalLink1.xml.rels", Relation("externalLinkPath", d.Link)));
        return Zip([.. parts]);
    }

    public static byte[] PowerPoint(Doc d)
    {
        const string ns = "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";
        var parts = Common(d);
        parts.Add(("ppt/presentation.xml", $"<p:presentation {ns}/>"));
        if (d.Commenter != null) parts.Add(("ppt/commentAuthors.xml", $"<p:cmAuthorLst {ns}><p:cmAuthor id=\"0\" name=\"{X(d.Commenter)}\" initials=\"x\"/></p:cmAuthorLst>"));
        return Zip([.. parts]);
    }

    public static byte[] Pdf(string? author = null, string? producer = null, string extra = "")
    {
        static string Hex(string s) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(s)) + ">";
        var info = (author == null ? "" : "/Author " + Hex(author)) + (producer == null ? "" : "/Producer " + Hex(producer));
        return Encoding.Latin1.GetBytes($"%PDF-1.7\n1 0 obj\n<</Type/Catalog/Pages 2 0 R>>\nendobj\n2 0 obj\n<</Type/Pages/Kids[]/Count 0>>\nendobj\n3 0 obj\n<<{info}>>\nendobj\n{extra}trailer\n<</Size 4/Root 1 0 R/Info 3 0 R>>\nstartxref\n0\n%%EOF\n");
    }

    /// <summary>Yalnızca bilgi bölümü olan en küçük JPEG. Konum varsa uydurma ve sabittir.</summary>
    public static byte[] Photo(string? model = null, bool hasLocation = false)
    {
        var tiff = new List<byte>("II*\0"u8.ToArray());
        void U16(int v) { var b = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)v); tiff.AddRange(b); }
        void U32(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); tiff.AddRange(b); }
        void Entry(int tag, int type, int count, int value) { U16(tag); U16(type); U32(count); U32(value); }
        var text = Encoding.UTF8.GetBytes((model ?? "") + "\0");
        var entries = (model != null ? 1 : 0) + (hasLocation ? 1 : 0);
        var after = 8 + 2 + entries * 12 + 4;
        U32(8);
        U16(entries);
        if (model != null) Entry(0x0110, 2, text.Length, after);
        if (hasLocation) Entry(0x8825, 4, 1, after + (model != null ? text.Length : 0));
        U32(0);
        if (model != null) tiff.AddRange(text);
        if (hasLocation)
        {
            var values = tiff.Count + 2 + 2 * 12 + 4;
            U16(2);
            Entry(2, 5, 3, values);
            Entry(4, 5, 3, values);
            U32(0);
            for (var i = 0; i < 3; i++) { U32(1); U32(1); }
        }
        byte[] body = [.. "Exif\0\0"u8, .. tiff];
        return [0xFF, 0xD8, 0xFF, 0xE1, (byte)((body.Length + 2) >> 8), (byte)(body.Length + 2), .. body, 0xFF, 0xDA, 0, 2, 0xFF, 0xD9];
    }
}
