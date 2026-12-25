using System.Windows;
using System.Windows.Controls;

namespace Crypton.DocLeak.App.Services;

/// <summary>Tema ile uyumlu onay penceresi. Enter ve Esc vazgeçer.</summary>
public static class Dialogs
{
    public static bool ConfirmShowNames() => Confirm(
        "Gerçek adlar gösterilsin mi?",
        "Kişi, dosya, klasör ve sunucu adları bu ekranda açık yazılacak. Ekranınızı paylaşıyorsanız ya da yanınızda biri varsa bekleyin.",
        "Rapor yine maskeli kalır. Yeni taramada adlar yeniden gizlenir.",
        "Adları göster");

    private static bool Confirm(string title, string message, string note, string confirmText)
    {
        var window = new Window
        {
            Title = "Crypton DocLeak",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Style = (Style)Application.Current.FindResource("CryptonWindow"),
            Owner = Application.Current.MainWindow,
        };
        window.SourceInitialized += (_, _) => DarkTitleBar.Apply(window);
        var ok = new Button { Content = confirmText, MinWidth = 90 };
        ok.Click += (_, _) => window.DialogResult = true;
        var cancel = new Button { Content = "Gizli kalsın", MinWidth = 90, Margin = new Thickness(0), IsCancel = true, IsDefault = true, Style = (Style)Application.Current.FindResource("AccentButton") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var root = new StackPanel { Margin = new Thickness(22) };
        root.Children.Add(Text(title, "PanelTitle"));
        root.Children.Add(Text(message, "Wrapped"));
        root.Children.Add(Text(note, "Hint"));
        root.Children.Add(buttons);
        window.Content = root;
        window.Loaded += (_, _) => cancel.Focus();
        return window.ShowDialog() == true;
    }

    private static TextBlock Text(string text, string style) =>
        new() { Text = text, Style = (Style)Application.Current.FindResource(style), Margin = new Thickness(0, 0, 0, 8) };
}
