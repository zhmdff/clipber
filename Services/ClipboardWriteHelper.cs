using System.Windows;
using System.Windows.Media.Imaging;
using Clipber.Models;

namespace Clipber.Services;

public static class ClipboardWriteHelper
{
    public static void Copy(ClipEntry entry)
    {
        if (entry.Type == ClipType.Image && entry.ImageData is not null)
        {
            using var ms = new MemoryStream(entry.ImageData);
            var img = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Clipboard.SetImage(img);
        }
        else if (entry.TextContent is not null)
        {
            Clipboard.SetText(entry.TextContent);
        }
    }
}
