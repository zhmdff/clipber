using System.Globalization;
using System.Windows.Data;
using Binding = System.Windows.Data.Binding;

namespace Clipber.Converters;

/// <summary>Binds a radio button to one value of a nullable enum; the parameter is that value.</summary>
public class EnumEqualsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => Equals(value, parameter);

    public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? parameter : Binding.DoNothing;
}
