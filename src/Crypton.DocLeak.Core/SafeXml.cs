using System.Xml;

namespace Crypton.DocLeak.Core;

internal static class SafeXml
{
    /// <summary>DTD yasak, dış kaynak yok, boyut sınırlı.</summary>
    public static XmlReader Open(Stream stream, ReadBudget budget)
    {
        var counted = new CountedStream(stream);
        return new LimitedXmlReader(XmlReader.Create(counted, Settings()), counted, budget);
    }

    private static XmlReaderSettings Settings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        MaxCharactersInDocument = ReadBudget.MaxPartBytes,
        MaxCharactersFromEntities = 1024,
        CloseInput = false,
    };

    /// <summary>Tek XML öğesi için okunan baytı sayar: milyonlarca öznitelikli tek etiket belleği doldurmasın.</summary>
    private sealed class CountedStream(Stream inner) : Stream
    {
        private const int MaxNodeBytes = 4 << 20;
        public int Taken;
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            var n = inner.Read(buffer);
            if ((Taken += n) > MaxNodeBytes) throw new LimitException();
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Her adımda süreyi, iç içeliği ve öğe boyutunu denetler; gerisini asıl okuyucuya bırakır.</summary>
    private sealed class LimitedXmlReader(XmlReader inner, CountedStream stream, ReadBudget budget) : XmlReader
    {
        private const int MaxDepth = 1000;
        public override bool Read()
        {
            budget.Check();
            stream.Taken = 0;
            if (!inner.Read()) return false;
            return inner.Depth <= MaxDepth ? true : throw new LimitException();
        }
        public override int AttributeCount => inner.AttributeCount;
        public override string BaseURI => inner.BaseURI;
        public override int Depth => inner.Depth;
        public override bool EOF => inner.EOF;
        public override bool IsEmptyElement => inner.IsEmptyElement;
        public override string LocalName => inner.LocalName;
        public override XmlNameTable NameTable => inner.NameTable;
        public override string NamespaceURI => inner.NamespaceURI;
        public override XmlNodeType NodeType => inner.NodeType;
        public override string Prefix => inner.Prefix;
        public override ReadState ReadState => inner.ReadState;
        public override string Value => inner.Value;
        public override string GetAttribute(int i) => inner.GetAttribute(i);
        public override string? GetAttribute(string name) => inner.GetAttribute(name);
        public override string? GetAttribute(string name, string? namespaceURI) => inner.GetAttribute(name, namespaceURI);
        public override string? LookupNamespace(string prefix) => inner.LookupNamespace(prefix);
        public override bool MoveToAttribute(string name) => inner.MoveToAttribute(name);
        public override bool MoveToAttribute(string name, string? ns) => inner.MoveToAttribute(name, ns);
        public override bool MoveToElement() => inner.MoveToElement();
        public override bool MoveToFirstAttribute() => inner.MoveToFirstAttribute();
        public override bool MoveToNextAttribute()
        {
            budget.Check();
            return inner.MoveToNextAttribute();
        }
        public override bool ReadAttributeValue() => inner.ReadAttributeValue();
        public override void ResolveEntity() => inner.ResolveEntity();
        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}

/// <summary>PDF ve fotoğrafların içindeki XMP kaydı (dosya bilgilerinin XML hâli).</summary>
internal static class XmpReader
{
    private const int MaxDepth = 64;

    public static void Read(Stream stream, LeakRules rules, ReadBudget budget, string where)
    {
        using var xml = SafeXml.Open(stream, budget);
        var names = new Stack<string>();
        while (xml.Read())
        {
            switch (xml.NodeType)
            {
                case XmlNodeType.Element:
                    if (names.Count >= MaxDepth) throw new LimitException();
                    var name = xml.LocalName;
                    var isEmpty = xml.IsEmptyElement;
                    while (xml.MoveToNextAttribute())
                        if (xml.Prefix is not ("xmlns" or "xml" or "rdf" or "x") && xml.LocalName != "xmlns") Value(xml.LocalName, xml.Value);
                    if (!isEmpty) names.Push(name);
                    break;
                case XmlNodeType.EndElement:
                    names.Pop();
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA:
                    Value(names.FirstOrDefault(n => n is not ("li" or "Seq" or "Bag" or "Alt" or "Description" or "value")) ?? "", xml.Value);
                    break;
            }
        }

        void Value(string property, string value)
        {
            switch (property)
            {
                case "creator" or "Author" or "Artist" or "OwnerName" or "CameraOwnerName" or "CaptionWriter" or "LastModifiedBy" or "Manager":
                    rules.Person(value, "Yazar", where);
                    break;
                case "Producer" or "CreatorTool" or "softwareAgent" or "Software":
                    rules.Program(value, where);
                    break;
                case "Model": rules.Device(value, where); break;
                case "SerialNumber" or "BodySerialNumber" or "LensSerialNumber": rules.Serial(value, where); break;
                case "Company": rules.Company(value, where); break;
                case "GPSLatitude" or "GPSLongitude" or "GPSPosition": rules.Location(where); break; // değer aktarılmaz
                default: rules.Text(value, where); break;
            }
        }
    }
}
