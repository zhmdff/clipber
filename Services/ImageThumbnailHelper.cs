using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clipber.Services;

public static class ImageThumbnailHelper
{
    public static (byte[]? Thumbnail, int Width, int Height, long SizeBytes) ProcessImage(byte[] imageBytes)
    {
        ArgumentNullException.ThrowIfNull(imageBytes);

        var sizeBytes = (long)imageBytes.Length;
        try
        {
            using var ms = new MemoryStream(imageBytes);
            var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            var width = frame.PixelWidth;
            var height = frame.PixelHeight;

            if (width <= 0 || height <= 0)
                return (null, 0, 0, sizeBytes);

            const int maxSide = 160;
            byte[] thumbBytes;

            if (width <= maxSide && height <= maxSide && sizeBytes <= 20 * 1024)
            {
                thumbBytes = imageBytes;
            }
            else
            {
                var scale = Math.Min((double)maxSide / width, (double)maxSide / height);
                var targetWidth = Math.Max(1, (int)Math.Round(width * scale));
                var targetHeight = Math.Max(1, (int)Math.Round(height * scale));

                var scaled = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
                scaled.Freeze();

                var encoder = new JpegBitmapEncoder { QualityLevel = 80 };
                encoder.Frames.Add(BitmapFrame.Create(scaled));

                using var outMs = new MemoryStream();
                encoder.Save(outMs);
                thumbBytes = outMs.ToArray();
            }

            return (thumbBytes, width, height, sizeBytes);
        }
        catch
        {
            return (null, 0, 0, sizeBytes);
        }
    }
}
