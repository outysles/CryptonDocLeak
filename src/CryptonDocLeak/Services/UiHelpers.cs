using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;

namespace Crypton.DocLeak.App.Services;

public sealed class InverseBoolToVisConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class NullToVisConverter : IValueConverter
{
    public object Convert(object? value, Type t, object p, CultureInfo c) => value == null ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Enum adından temadaki simgeyi bulur: People → IconPeople.</summary>
public sealed class IconConverter : IValueConverter
{
    public object? Convert(object? value, Type t, object p, CultureInfo c) => value == null ? null : Application.Current.TryFindResource("Icon" + value);
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Kendi kendine açılmayan anahtar: basılınca yalnızca Request çalışır, IsChecked görünüm modelinden gelir.
/// Böylece onay verilmezse anahtar hiç açılmış görünmez.</summary>
public sealed class RequestToggle : ToggleButton
{
    public static readonly DependencyProperty RequestProperty = DependencyProperty.Register(nameof(Request), typeof(ICommand), typeof(RequestToggle));
    public ICommand? Request { get => (ICommand?)GetValue(RequestProperty); set => SetValue(RequestProperty, value); }
    protected override void OnToggle() => Request?.Execute(null);
}

public static class DarkTitleBar
{
    [DllImport("dwmapi.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    /// <summary>Başlık çubuğunu koyu yapar; eski Windows sürümü desteklemiyorsa bir şey değişmez.</summary>
    public static void Apply(Window window)
    {
        var on = 1;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref on, sizeof(int));
    }
}
