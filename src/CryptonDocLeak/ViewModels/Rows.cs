using Crypton.DocLeak.App.Mvvm;

namespace Crypton.DocLeak.App.ViewModels;

public enum Page { Start, Findings, Files, Report }
public enum ScanState { Idle, Scanning, Done, Error }

public sealed class NavItem(Page page, string title) : ObservableObject
{
    private bool _isEnabled = page == Page.Start;
    private string? _badge;
    public Page Page => page;
    public string Title => title;
    public bool IsEnabled { get => _isEnabled; set => Set(ref _isEnabled, value); }
    public string? Badge { get => _badge; set => Set(ref _badge, value); }
}

/// <summary>Başlangıçtaki "Hangi dosyalara bakılsın?" satırı.</summary>
public sealed class TypeOption(DocType type, string title, string extensions, string allExtensions, Action changed) : ObservableObject
{
    private bool _isOn = true;
    public DocType Type => type;
    public string Title => title;
    public string Extensions => extensions;
    public string AllExtensions => "Baktığı uzantılar: " + allExtensions;
    public bool IsOn { get => _isOn; set { if (Set(ref _isOn, value)) changed(); } }
}

/// <summary>Dosyalar sayfasındaki süzgeç düğmesi.</summary>
public sealed class FileFilter(string title, Func<FileRow, bool> match) : ObservableObject
{
    private int _count;
    public string Title => title;
    public int Count { get => _count; set { if (Set(ref _count, value)) Raise(nameof(AutomationName)); } }
    public string AutomationName => $"{title}, {_count} dosya";
    public bool Match(FileRow file) => match(file);
}
