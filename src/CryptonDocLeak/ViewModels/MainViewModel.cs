using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using Crypton.DocLeak.App.Mvvm;
using Microsoft.Win32;

namespace Crypton.DocLeak.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly IDocScanner _scanner;
    private readonly Func<bool> _confirmShowNames;
    private readonly Action<ScanOutput, ReportFormat, string> _writeReport;
    private CancellationTokenSource? _scan;
    private string? _folder;
    private ScanOutput _result = new([], default);
    private Page _page;
    private LeakGroup? _selectedGroup;
    private FileRow? _selectedFile;
    private FileFilter _currentFilter;
    private LeakGroup? _groupFilter;
    private string _search = "";
    private bool _showNames;
    private bool _includeSubfolders = true;

    /// <param name="confirmShowNames">Adlar gösterilmeden önceki onay penceresi.</param>
    /// <param name="writeReport">Maskeli raporu yazar.</param>
    public MainViewModel(IDocScanner scanner, Func<bool> confirmShowNames, Action<ScanOutput, ReportFormat, string> writeReport)
    {
        (_scanner, _confirmShowNames, _writeReport) = (scanner, confirmShowNames, writeReport);
        IsDemo = scanner is DemoScanner;
        NavItems = [new(Page.Start, "Klasör seç"), new(Page.Findings, "Saldırgan ne öğrenir"), new(Page.Files, "Dosyalar"), new(Page.Report, "Rapor")];
        TypeOptions =
        [
            new(DocType.Word, "Word", "docx, docm", "docx, docm, dotx, dotm", OptionsChanged),
            new(DocType.Excel, "Excel", "xlsx, xlsm", "xlsx, xlsm, xltx, xltm", OptionsChanged),
            new(DocType.PowerPoint, "PowerPoint", "pptx, pptm", "pptx, pptm, ppsx, ppsm, potx, potm", OptionsChanged),
            new(DocType.Pdf, "PDF", "pdf", "pdf", OptionsChanged),
            new(DocType.Photo, "Fotoğraf", "jpg, jpeg", "jpg, jpeg, jpe, jfif", OptionsChanged),
        ];
        Filters =
        [
            new("Hepsi", _ => true),
            new("Bilgi bırakan", f => f.HasTraces),
            new("İz görülmedi", f => f.IsNoTrace),
            new("Okunamayan veya eksik", f => f.IsIncomplete),
        ];
        _currentFilter = Filters[0];
        FilesView = CreateView();

        PickFolderCommand = new RelayCommand(PickFolder, () => CanStart);
        RescanCommand = new RelayCommand(() => _ = ScanAsync(), () => CanStart && HasFolder);
        StopCommand = new RelayCommand(StopScan);
        GoStartCommand = new RelayCommand(() => CurrentPage = Page.Start);
        ToggleNamesCommand = new RelayCommand(ToggleNames, () => IsDone);
        ShowGroupFilesCommand = new RelayCommand(() => ShowFiles(1, SelectedGroup), () => SelectedGroup != null);
        ShowIncompleteCommand = new RelayCommand(() => ShowFiles(3, null));
        ClearGroupFilterCommand = new RelayCommand(() => GroupFilter = null);
        SaveHtmlCommand = new RelayCommand(() => SaveReport(ReportFormat.Html), () => IsDone);
        SaveCsvCommand = new RelayCommand(() => SaveReport(ReportFormat.Csv), () => IsDone);
    }

    public ICommand PickFolderCommand { get; }
    public ICommand RescanCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand GoStartCommand { get; }
    public ICommand ToggleNamesCommand { get; }
    public ICommand ShowGroupFilesCommand { get; }
    public ICommand ShowIncompleteCommand { get; }
    public ICommand ClearGroupFilterCommand { get; }
    public ICommand SaveHtmlCommand { get; }
    public ICommand SaveCsvCommand { get; }

    // Gezinme ve durum
    public bool IsDemo { get; }
    public IReadOnlyList<NavItem> NavItems { get; }
    public ScanState State { get; private set; }
    public bool IsDone => State == ScanState.Done;
    public string Status { get; private set; } = "Hazır.";
    public NavItem? CurrentNav
    {
        get => NavItems[(int)_page];
        set { if (value is { IsEnabled: true }) CurrentPage = value.Page; }
    }
    public Page CurrentPage
    {
        get => _page;
        set { if (Set(ref _page, value)) RaiseScreen(); }
    }
    public bool IsStartVisible => _page == Page.Start && State is (ScanState.Idle or ScanState.Done);
    public bool IsScanningVisible => State == ScanState.Scanning;
    public bool IsErrorVisible => State == ScanState.Error;
    public bool IsFindingsVisible => IsDone && _page == Page.Findings && HasLeaks;
    public bool IsEmptyVisible => IsDone && _page == Page.Findings && !HasLeaks;
    public bool IsFilesVisible => IsDone && _page == Page.Files;
    public bool IsReportVisible => IsDone && _page == Page.Report;

    // Başlangıç
    public IReadOnlyList<TypeOption> TypeOptions { get; }
    public bool IncludeSubfolders { get => _includeSubfolders; set => Set(ref _includeSubfolders, value); }
    public bool HasFolder => _folder != null;
    public bool CanStart => State != ScanState.Scanning && TypeOptions.Any(t => t.IsOn);
    /// <summary>Bırakılan şey klasör değilse ya da hiç tür seçilmediyse kısa uyarı.</summary>
    public string? StartWarning { get; private set; }

    // Tarama
    public int ScanDone { get; private set; }
    public int ScanTotal { get; private set; } = 1;
    public bool IsCounting { get; private set; }
    public string ScanTotalText { get; private set; } = "";
    public string ScanCurrent { get; private set; } = "";
    public int ScanLeaky { get; private set; }
    public int ScanIncomplete { get; private set; }

    // Hata ve boş sonuç
    public string ErrorTitle { get; private set; } = "";
    public string ErrorText { get; private set; } = "";
    public string EmptyTitle => TotalCount == 0 ? "Bu klasörde bakılacak dosya yok" : LookedCount == 0 ? "Hiçbir dosyaya tam bakılamadı" : "Baktığımız yerlerde iz görmedik";
    public string EmptyText => TotalCount == 0
        ? "Seçtiğiniz türlerde dosya bulamadık. Başka bir klasör seçin ya da daha çok tür işaretleyin."
        : LookedCount == 0 ? "Bu yüzden içlerinde ne kaldığını bilmiyoruz. Nedenleri dosya listesinde."
        : $"{LookedCount} dosyaya baktık. Bu sonuç dosyaların temiz olduğunu garanti etmez: sayfadaki yazıya ve resimlerin üzerindeki yazıya bakmıyoruz.";

    // Sonuç
    public IReadOnlyList<LeakGroup> Groups { get; private set; } = [];
    public bool HasLeaks => Groups.Count > 0;
    public int TotalCount => _result.Files.Count;
    public int LeakyCount => _result.Files.Count(f => f.HasTraces);
    public int NoTraceCount => _result.Files.Count(f => f.IsNoTrace);
    public int IncompleteCount => _result.Files.Count(f => f.IsIncomplete);
    public bool HasIncomplete => IncompleteCount > 0;
    private int LookedCount => TotalCount - IncompleteCount;
    public string HighText => $"Yüksek önemli iz: {_result.Files.Count(f => f.HasTraces && f.Tone == Tone.High)} dosya";
    public string IncompleteText => $"{IncompleteCount} dosya okunamadı veya eksik okundu.";
    public string NoTraceNote => NoTraceCount == 0 ? "Bir dosyada iz görülmemesi temiz olduğu anlamına gelmez." : $"İz görülmeyen {NoTraceCount} dosya temiz demek değildir.";
    /// <summary>Girilmeyen klasör varsa söyler; yoksa null.</summary>
    public string? SkippedNote => _result.SkippedNote;
    public LeakGroup? SelectedGroup { get => _selectedGroup; set => Set(ref _selectedGroup, value); }

    // Dosyalar
    public IReadOnlyList<FileFilter> Filters { get; }
    public ICollectionView FilesView { get; private set; }
    public bool IsListEmpty => FilesView.IsEmpty;
    public FileFilter CurrentFilter
    {
        get => _currentFilter;
        // Liste kutusu yenilenirken null yazabiliyor; süzgeç hep seçili kalır.
        set { if (value != null && Set(ref _currentFilter, value)) RefreshFiles(); }
    }
    public LeakGroup? GroupFilter
    {
        get => _groupFilter;
        private set { if (Set(ref _groupFilter, value)) RefreshFiles(); }
    }
    /// <summary>Yalnızca ekranda görünen adda arar; adlar gizliyken gerçek adı ele vermez.</summary>
    public string Search { get => _search; set { if (Set(ref _search, value)) RefreshFiles(); } }
    public FileRow? SelectedFile
    {
        get => _selectedFile;
        set { if (Set(ref _selectedFile, value)) Raise(nameof(HasSelectedFile)); }
    }
    public bool HasSelectedFile => _selectedFile != null;

    // Ad maskesi
    public bool ShowNames => _showNames;
    public string NamesText => _showNames ? "Adlar bu ekranda açık. Rapor yine gizli kalır." : "Adlar şu an gizli. Rapor her zaman gizli kalır.";

    // Rapor
    public string ReportDateText => ReportWriter.DateLine(_result);

    /// <summary>Sürükle bırak: yalnızca tek klasör kabul edilir.</summary>
    public void DropPaths(string[] paths)
    {
        if (!CanStart) return;
        if (paths.Length == 1 && Directory.Exists(paths[0])) StartScan(paths[0]);
        else SetWarning(paths.Length > 1 ? "Tek seferde bir klasör bırakın." : "Dosya değil, klasör bırakın.");
    }

    public void StartScan(string folder)
    {
        _folder = folder;
        Raise(nameof(HasFolder));
        _ = ScanAsync();
    }

    public void StopScan()
    {
        if (_scan != null) _scan.Cancel();
        else if (State == ScanState.Scanning) SetState(ScanState.Idle, "Tarama durduruldu."); // "--ekran tarama": arkada iş yok
    }

    private void PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Bakılacak klasörü seçin" };
        if (dialog.ShowDialog() == true) StartScan(dialog.FolderName);
    }

    private async Task ScanAsync()
    {
        if (State == ScanState.Scanning || _folder == null) return;
        var before = (State, Page: _page, Status, ErrorTitle, ErrorText);
        SetWarning(null);
        using var scan = _scan = new CancellationTokenSource();
        ShowProgress(new(0, null, null, 0, 0));
        _page = Page.Start;
        SetState(ScanState.Scanning, "Taranıyor…");
        var progress = new Progress<ScanProgress>(p => { if (State == ScanState.Scanning && !scan.IsCancellationRequested) ShowProgress(p); });
        try
        {
            var request = new ScanRequest(_folder, TypeOptions.Where(t => t.IsOn).Select(t => t.Type).ToHashSet(), IncludeSubfolders);
            ShowResult(await _scanner.ScanAsync(request, progress, scan.Token).WaitAsync(scan.Token));
        }
        catch (OperationCanceledException)
        {
            _page = before.Page;
            (ErrorTitle, ErrorText) = (before.ErrorTitle, before.ErrorText);
            SetState(before.State, before.State == ScanState.Done ? before.Status : "Tarama durduruldu.");
        }
        catch (LinkedFolderException)
        {
            ShowError("Bu bir klasör bağlantısı", "Başka bir klasörü gösteriyor. Bağlantıların gösterdiği yere gitmiyoruz; asıl klasörü seçin.");
        }
        catch (Exception)
        {
            ShowFolderError();
        }
        finally { _scan = null; }
    }

    private void ShowProgress(ScanProgress p)
    {
        (ScanDone, ScanTotal, IsCounting, ScanLeaky, ScanIncomplete) = (p.Done, Math.Max(1, p.Total ?? 1), p.Total == null, p.LeakyCount, p.IncompleteCount);
        ScanTotalText = p.Total == null ? "dosya" : $"/ {p.Total} dosya";
        ScanCurrent = p.Current == null ? "Dosyalar sayılıyor." : "Şu an: " + p.Current;
        foreach (var name in new[] { nameof(ScanDone), nameof(ScanTotal), nameof(IsCounting), nameof(ScanLeaky), nameof(ScanIncomplete), nameof(ScanTotalText), nameof(ScanCurrent) }) Raise(name);
    }

    private void ShowFolderError() => ShowError("Klasör okunamadı", "Klasör taşınmış olabilir ya da açma izniniz yok. Yeniden deneyin veya başka bir klasör seçin.");

    private void ShowError(string title, string text)
    {
        (ErrorTitle, ErrorText) = (title, text);
        SetState(ScanState.Error, "Tarama tamamlanamadı.");
    }

    private void ShowResult(ScanOutput result)
    {
        SetNames(false); // yeni sonuç hep gizli başlar
        _result = result;
        Groups = Grouping.From(result.Files);
        foreach (var filter in Filters) filter.Count = result.Files.Count(filter.Match);
        _currentFilter = Filters[HasLeaks ? 1 : 0];
        (_groupFilter, _search, _selectedFile, _selectedGroup) = (null, "", null, null);
        FilesView = CreateView();
        NavItems[(int)Page.Files].Badge = result.Files.Count.ToString(Texts.Turkish);
        _page = Page.Findings;
        SetState(ScanState.Done, $"Son tarama: {result.TakenAt:HH:mm}, {result.Files.Count} dosya");
        Raise(""); // sonuçla birlikte bütün özellikler değişir
        SelectedGroup = Groups.FirstOrDefault();
        SelectedFile = FilesView.Cast<FileRow>().FirstOrDefault();
    }

    private void ShowFiles(int filter, LeakGroup? group)
    {
        (_currentFilter, _groupFilter, _search) = (Filters[filter], group, "");
        Raise(nameof(CurrentFilter));
        Raise(nameof(GroupFilter));
        Raise(nameof(Search));
        RefreshFiles();
        CurrentPage = Page.Files;
    }

    /// <summary>Sıra çekirdekten gelir; görünüme sıralama konmaz.</summary>
    private ListCollectionView CreateView() => new(_result.Files.ToList())
    {
        Filter = o => o is FileRow f && _currentFilter.Match(f)
            && (_groupFilter == null || f.Traces.Any(t => t.Kind == _groupFilter.Kind))
            && (_search.Trim() is "" || Contains(f.Name) || Contains(f.Folder)),
    };

    private bool Contains(MaskedName name) => Texts.Turkish.CompareInfo.IndexOf(name.Display, _search.Trim(), System.Globalization.CompareOptions.IgnoreCase) >= 0;

    private void RefreshFiles()
    {
        var keep = _selectedFile;
        FilesView.Refresh();
        Raise(nameof(IsListEmpty));
        SelectedFile = keep != null && FilesView.Contains(keep) ? keep : FilesView.Cast<FileRow>().FirstOrDefault();
    }

    private void ToggleNames()
    {
        if (!_showNames && !_confirmShowNames()) return;
        SetNames(!_showNames);
        if (_search != "") RefreshFiles();
    }

    private void SetNames(bool show)
    {
        _showNames = show;
        foreach (var file in _result.Files)
        {
            file.Name.Show = show;
            file.Folder.Show = show;
            foreach (var trace in file.Traces) trace.Name.Show = show;
        }
        Raise(nameof(ShowNames));
        Raise(nameof(NamesText));
    }

    private void SaveReport(ReportFormat format)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Raporu kaydet",
            Filter = format == ReportFormat.Html ? "Web sayfası (*.html)|*.html" : "Tablo (*.csv)|*.csv",
            FileName = $"{(IsDemo ? "ornek-" : "")}docleak-raporu-{_result.TakenAt:yyyy-MM-dd}",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _writeReport(_result, format, dialog.FileName);
            SetStatus("Maskeli rapor kaydedildi.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus("Rapor kaydedilemedi. Başka bir klasör seçip yeniden deneyin.");
        }
    }

    private void OptionsChanged()
    {
        SetWarning(CanStart || State == ScanState.Scanning ? null : "En az bir dosya türü seçin.");
        CommandManager.InvalidateRequerySuggested();
    }

    private void SetWarning(string? text)
    {
        StartWarning = text;
        Raise(nameof(StartWarning));
    }

    private void SetStatus(string status)
    {
        Status = status;
        Raise(nameof(Status));
    }

    private void SetState(ScanState state, string status)
    {
        State = state;
        foreach (var item in NavItems) item.IsEnabled = state == ScanState.Done || item.Page == Page.Start;
        if (state != ScanState.Done) _page = Page.Start;
        RaiseScreen();
        Raise(nameof(State));
        Raise(nameof(IsDone));
        Raise(nameof(ErrorTitle));
        Raise(nameof(ErrorText));
        SetStatus(status);
        CommandManager.InvalidateRequerySuggested();
    }

    private void RaiseScreen()
    {
        foreach (var name in new[] { nameof(CurrentPage), nameof(CurrentNav), nameof(IsStartVisible), nameof(IsScanningVisible), nameof(IsErrorVisible), nameof(IsFindingsVisible), nameof(IsEmptyVisible), nameof(IsFilesVisible), nameof(IsReportVisible) }) Raise(name);
    }

    /// <summary>--demo --ekran: ekran görüntüsü ve deneme için doğrudan bir ekranı açar. Örnek veri dışında çalışmaz.</summary>
    public void OpenDemoScreen(string? screen)
    {
        if (!IsDemo) return;
        _folder = "ornek";
        Raise(nameof(HasFolder));
        switch (screen)
        {
            case "baslangic": return;
            case "tarama":
                ShowProgress(DemoScanner.Halfway);
                SetState(ScanState.Scanning, "Taranıyor…");
                return;
            case "hata":
                ShowFolderError();
                return;
            case "bos":
                ShowResult(DemoScanner.ResultWithoutTraces());
                return;
            case null:
                _ = ScanAsync();
                return;
        }
        ShowResult(DemoScanner.Result());
        if (screen == "dosyalar") CurrentPage = Page.Files;
        else if (screen == "okunamayan") ShowFiles(3, null);
        else if (screen == "rapor") CurrentPage = Page.Report;
    }
}
