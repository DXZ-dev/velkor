using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Velkor.App.Controls;

/// <summary>Visible si el valor (int) es igual al parámetro.</summary>
public sealed class EqualsToVisibility : IValueConverter
{
    public object Convert(object value, Type t, object parameter, CultureInfo c) =>
        value?.ToString() == parameter?.ToString() ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object parameter, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Visible si el valor no es null (y si es bool, si es true; con parámetro "not", al revés).</summary>
public sealed class ToVisibility : IValueConverter
{
    public object Convert(object value, Type t, object parameter, CultureInfo c)
    {
        bool v = value switch { null => false, bool b => b, string s => s.Length > 0, int i => i > 0, _ => true };
        if (parameter as string == "not") v = !v;
        return v ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type t, object parameter, CultureInfo c) => Binding.DoNothing;
}

public sealed class Inverse : IValueConverter
{
    public object Convert(object value, Type t, object parameter, CultureInfo c) => value is bool b ? !b : value;
    public object ConvertBack(object value, Type t, object parameter, CultureInfo c) => value is bool b ? !b : value;
}

/// <summary>value == parameter → true (para botones de opción).</summary>
public sealed class EqualsToBool : IValueConverter
{
    public object Convert(object value, Type t, object parameter, CultureInfo c) => value?.ToString() == parameter?.ToString();
    public object ConvertBack(object value, Type t, object parameter, CultureInfo c) => Binding.DoNothing;
}
