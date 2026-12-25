using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Crypton.DocLeak.App.Services;
using Crypton.DocLeak.App.ViewModels;

namespace Crypton.DocLeak.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Küçük dizüstü ekranında pencere görev çubuğunun altına taşmasın.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) old.PropertyChanged -= OnViewModelChanged;
            if (e.NewValue is MainViewModel vm) vm.PropertyChanged += OnViewModelChanged;
        };
    }

    private MainViewModel Vm => (MainViewModel)DataContext;

    /// <summary>Basılan düğme ekrandan kalkınca klavye odağı kaybolmasın.</summary>
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.State)) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (Keyboard.FocusedElement is UIElement { IsVisible: true } and not Window) return;
            Control target = Vm.State switch
            {
                ScanState.Scanning => StopButton,
                ScanState.Error => RetryButton,
                _ => Nav,
            };
            target.Focus();
        });
    }

    private void OnGroupChanged(object sender, SelectionChangedEventArgs e) => GroupDetail.ScrollToTop();
    private void OnFileChanged(object sender, SelectionChangedEventArgs e) => FileDetail.ScrollToTop();

    private void OnFind(object sender, ExecutedRoutedEventArgs e)
    {
        SearchInput.Focus();
        SearchInput.SelectAll();
    }

    private void OnCanFind(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = DataContext is MainViewModel { IsFilesVisible: true };

    // Bırakılan şeyin yalnızca yolu alınır; hiçbir dosya açılmaz ya da çalıştırılmaz.
    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && Vm.CanStart ? DragDropEffects.Copy : DragDropEffects.None;
        DropOutline.Stroke = (Brush)FindResource(e.Effects == DragDropEffects.Copy ? "Accent" : "BorderStrong");
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => DropOutline.Stroke = (Brush)FindResource("BorderStrong");

    private void OnDrop(object sender, DragEventArgs e)
    {
        OnDragLeave(sender, e);
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) Vm.DropPaths(paths);
        e.Handled = true;
    }
}
