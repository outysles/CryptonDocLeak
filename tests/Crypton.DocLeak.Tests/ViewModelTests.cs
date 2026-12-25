using Crypton.DocLeak.App.ViewModels;

namespace Crypton.DocLeak.Tests;

/// <summary>Yalnızca Windows'ta: ekran modeli tarayıcıya ve rapora doğru bağlı mı?</summary>
public class ViewModelTests
{
    private sealed class FakeScanner(Func<IProgress<ScanProgress>, CancellationToken, Task<ScanOutput>> scan) : IDocScanner
    {
        public Task<ScanOutput> ScanAsync(ScanRequest request, IProgress<ScanProgress> progress, CancellationToken ct) => scan(progress, ct);
    }

    private static MainViewModel Create(Func<IProgress<ScanProgress>, CancellationToken, Task<ScanOutput>> scan) => new(new FakeScanner(scan), () => true, (_, _, _) => { });

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    [Fact]
    public async Task Tarama_biter_adlar_acilir_yeni_sonucta_kapanir()
    {
        var vm = Create((_, _) => Task.FromResult(DemoScanner.Result() with { SkippedNote = "not" }));
        vm.StartScan("x");
        await Until(() => vm.IsDone);
        Assert.Equal((42, 17, 6, "not"), (vm.TotalCount, vm.LeakyCount, vm.IncompleteCount, vm.SkippedNote));
        Assert.True(vm.SaveHtmlCommand.CanExecute(null));
        vm.ToggleNamesCommand.Execute(null);
        Assert.Contains(vm.Groups[0].TopValues, v => v.Name.Display == "Ayşe Örnek");
        vm.RescanCommand.Execute(null);
        await Until(() => vm.IsDone);
        Assert.False(vm.ShowNames);
        Assert.DoesNotContain(vm.Groups[0].TopValues, v => v.Name.Display == "Ayşe Örnek");
    }

    [Fact]
    public async Task Durdurunca_baslangica_doner()
    {
        var vm = Create(async (_, ct) => { await Task.Delay(-1, ct); return null!; });
        vm.StartScan("x");
        Assert.True(vm.IsScanningVisible);
        vm.StopScan();
        await Until(() => vm.State == ScanState.Idle);
        Assert.Equal("Tarama durduruldu.", vm.Status);
    }

    [Fact]
    public async Task Hata_ve_baglanti_ayri_anlatilir_yol_yazilmaz()
    {
        var vm = Create((_, _) => throw new IOException(@"C:\gizli"));
        vm.StartScan(@"C:\gizli");
        await Until(() => vm.IsErrorVisible);
        Assert.DoesNotContain("gizli", vm.ErrorTitle + vm.ErrorText + vm.Status);
        vm = Create((_, _) => throw new LinkedFolderException());
        vm.StartScan("x");
        await Until(() => vm.IsErrorVisible);
        Assert.Contains("bağlantısı", vm.ErrorTitle);
    }
}
