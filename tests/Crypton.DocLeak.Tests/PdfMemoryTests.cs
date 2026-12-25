namespace Crypton.DocLeak.Tests;

/// <summary>Bellek ve süre ölçen testler başka testlerle aynı anda koşmaz.</summary>
[CollectionDefinition("Tek başına", DisableParallelization = true)]
public class AloneCollection;

/// <summary>Bulgu: milyonlarca küçük nesne ya da aynı uzun ada başvuran yorumlar PDF okurken belleği dolduruyordu.</summary>
[Collection("Tek başına")]
public class PdfMemoryTests
{
    private const string Head = "%PDF-1.7\n", End = "\ntrailer<<>>\nstartxref\n0\n%%EOF\n";

    [Fact]
    public void Tek_nesnedeki_oge_sayisi_sinirlidir()
    {
        var many = new StringBuilder().Insert(0, "[]", 1_500_000).ToString();
        Assert.Equal(FileProblem.Limited, Helpers.Read("a.pdf", Helpers.Bytes(Head, "1 0 obj<</Type/XRef/a[", many, "]>>stream\n\nendstream endobj", End)).Problem);
    }

    [Fact]
    public void Nesne_sayisi_sinirlidir()
    {
        var many = string.Concat(Enumerable.Range(1, 1_100_000).Select(i => $"{i} 0 obj 1\n"));
        Assert.Equal(FileProblem.Limited, Helpers.Read("a.pdf", Helpers.Bytes(Head, many, End)).Problem);
    }

    [Fact]
    public void Ayni_uzun_yorum_yazari_cogaltilamaz()
    {
        const int count = 300;
        var head = string.Concat(Enumerable.Range(1, count).Select(i => $"{i} 0 "));
        var random = new Random(1);
        var name = new string([.. Enumerable.Range(0, 1_000_000).Select(_ => (char)random.Next('a', 'z'))]);
        var pack = Helpers.Deflate(Encoding.ASCII.GetBytes(head + "<</Subtype/Text/T(" + name + ")>>"));
        long Live() => GC.GetTotalMemory(forceFullCollection: true);
        var before = Live();
        var held = 0L;
        var rules = new LeakRules(new AliasBook());
        var file = Helpers.Bytes(Head, $"9 0 obj<</Type/ObjStm/N {count}/First {head.Length}/Filter/FlateDecode/Length {pack.Length}>>stream\n", pack, "\nendstream endobj", End);
        // Okuma sırasında gerçekten tutulan bellek, ara ara tam temizlik yapılarak ölçülür.
        using var done = new ManualResetEventSlim();
        var watcher = new Thread(() => { while (!done.Wait(20)) held = Math.Max(held, Live() - before); });
        watcher.Start();
        DocScanner.ReadFile(new("Klasör", "a.pdf", DocType.Pdf, () => new MemoryStream(file)), rules, new ReadBudget(default));
        done.Set();
        watcher.Join();
        Assert.True(held < 100L << 20, $"{held >> 20} MB");
        Assert.Equal(FileProblem.Limited, rules.Problem);
    }
}
