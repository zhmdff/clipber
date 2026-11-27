using Clipber.Models;
using System.Globalization;
using System.Windows.Data;
using Wpf.Ui.Controls;

namespace Clipber.Converters;

/// <summary>Maps a <see cref="ClipType"/> to a Fluent symbol.</summary>
public class ClipTypeToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value switch
        {
            ClipType.Url => SymbolRegular.Link24,
            ClipType.Email => SymbolRegular.Mail24,
            ClipType.Code => SymbolRegular.Code24,
            ClipType.Image => SymbolRegular.Image24,
            ClipType.FilePath => SymbolRegular.Folder24,
            ClipType.Text => SymbolRegular.TextDescription24,
            _ => SymbolRegular.Clipboard24
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
