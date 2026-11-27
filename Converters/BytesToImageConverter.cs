using System.Globalization;
using System.Windows.Data;
using Clipber.Services;

namespace Clipber.Converters;

/// <summary>Converts image <see cref="byte[]"/> to a bitmap; the parameter is the decode height in pixels.</summary>
public class BytesToImageConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not byte[] bytes) return null;
        var height = int.TryParse(parameter as string, out var h) ? h : 0;
        return ThumbnailCache.Get(bytes, height);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
