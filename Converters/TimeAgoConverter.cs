using System.Globalization;
using System.Windows.Data;

namespace Clipber.Converters;

/// <summary>Converts a UTC <see cref="DateTime"/> to a human-readable "time ago" string.</summary>
public class TimeAgoConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not DateTime dt) return string.Empty;

        var diff = DateTime.UtcNow - dt;

        return diff.TotalSeconds switch
        {
            < 60 => "just now",
            < 3600 => $"{(int)diff.TotalMinutes}m ago",
            < 86400 => $"{(int)diff.TotalHours}h ago",
            < 86400 * 7 => $"{(int)diff.TotalDays}d ago",
            _ => dt.ToLocalTime().ToString("MMM d")
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
