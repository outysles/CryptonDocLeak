using System.Windows;
using Crypton.DocLeak.App.Services;
using Crypton.DocLeak.App.ViewModels;

namespace Crypton.DocLeak.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            MessageBox.Show("Beklenmeyen bir hata oldu. Uygulamayı kapatıp yeniden açın.\n\nHata türü: " + args.Exception.GetType().Name, "Crypton DocLeak", MessageBoxButton.OK, MessageBoxImage.Error);
        };
        var demo = e.Args.Contains("--demo");
        var viewModel = new MainViewModel(demo ? new DemoScanner() : new DocScanner(), Dialogs.ConfirmShowNames, ReportWriter.Write);
        MainWindow = new MainWindow { DataContext = viewModel };
        MainWindow.Closed += (_, _) => viewModel.StopScan();
        MainWindow.Show();
        var i = Array.IndexOf(e.Args, "--ekran");
        if (demo) viewModel.OpenDemoScreen(i >= 0 && i + 1 < e.Args.Length ? e.Args[i + 1] : null);
    }
}
