namespace Crypton.DocLeak.Tests;

public class DemoTests
{
    [Fact]
    public void Ornek_veri_gercek_hattan_gecer_ve_sayilar_tutar()
    {
        var files = DemoScanner.Result().Files;
        Assert.Equal((42, 17, 6, 19), (files.Count, files.Count(f => f.HasTraces), files.Count(f => f.IsIncomplete), files.Count(f => f.IsNoTrace)));
        string? Problem(int no) => files.Single(f => f.Name.Alias == $"Dosya {no}").Problem?.Title;
        Assert.Equal(["Eski dosya biçimi (.doc)", "Eski dosya biçimi (.xls)", FileProblem.Encrypted.Title, FileProblem.Limited.Title, FileProblem.CloudOnly.Title, FileProblem.Broken.Title],
            new[] { 17, 18, 31, 35, 38, 40 }.Select(Problem));
        Assert.Equal(Enum.GetValues<LeakKind>().Order(), Grouping.From(files).Select(g => g.Kind).Order());
        Assert.True(files.Select(f => f.HasTraces ? (int)f.Tone : 0).SequenceEqual(files.Select(f => f.HasTraces ? (int)f.Tone : 0).OrderDescending()));
    }

    [Fact]
    public void Bos_ornekte_iz_yok_ama_iki_dosya_eksik()
    {
        var files = DemoScanner.ResultWithoutTraces().Files;
        Assert.Equal((8, 0, 2), (files.Count, files.Count(f => f.HasTraces), files.Count(f => f.IsIncomplete)));
    }
}
