using Clipber.Models;
using System.Globalization;
using System.Windows.Data;

namespace Clipber.Converters;

/// <summary>Maps a <see cref="ClipType"/> to an emoji icon string.</summary>
public class ClipTypeToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is ClipType type)
        {
            return type switch
            {
                ClipType.Url => "🔗",
                ClipType.Email => "✉️",
                ClipType.Code => "💻",
                ClipType.Image => "🖼️",
                ClipType.FilePath => "📁",
                ClipType.Text => "📝",
                _ => "📋"
            };
        }
        return "📋";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
