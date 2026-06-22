using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Clipber.Converters;

public class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool b = false;
        if (value is bool bv)
        {
            b = bv;
        }
        else if (value is string s)
        {
            b = !string.IsNullOrWhiteSpace(s);
        }
        else if (value is System.Collections.IEnumerable enumerable)
        {
            var enumerator = enumerable.GetEnumerator();
            b = enumerator.MoveNext();
        }
        else if (value != null)
        {
            b = true;
        }

        if (Invert) b = !b;
        return b ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility v && v == Visibility.Visible;
}
