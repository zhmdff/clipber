using System.Security.Cryptography;
using System.Windows.Media.Imaging;

namespace Clipber.Services;

/// <summary>Decodes images at display size and keeps the most recently used small ones.</summary>
public static class ThumbnailCache
{
    public const int Capacity = 200;
    public const int MaxCacheableBytes = 256 * 1024;

    private static readonly object s_gate = new();
    private static readonly Dictionary<string, LinkedListNode<(string Key, BitmapSource Image)>> s_map = new();
    private static readonly LinkedList<(string Key, BitmapSource Image)> s_recent = new();

    public static int Count
    {
        get { lock (s_gate) return s_map.Count; }
    }

    public static BitmapSource? Get(byte[] bytes, int decodeHeight)
    {
        if (bytes.Length == 0) return null;
        if (bytes.Length > MaxCacheableBytes) return Decode(bytes, decodeHeight);

        var key = $"{Convert.ToHexString(SHA256.HashData(bytes))}:{decodeHeight}";
        lock (s_gate)
        {
            if (s_map.TryGetValue(key, out var hit))
            {
                s_recent.Remove(hit);
                s_recent.AddFirst(hit);
                return hit.Value.Image;
            }

            var image = Decode(bytes, decodeHeight);
            if (image is null) return null;

            s_map[key] = s_recent.AddFirst((key, image));
            if (s_map.Count > Capacity)
            {
                s_map.Remove(s_recent.Last!.Value.Key);
                s_recent.RemoveLast();
            }

            return image;
        }
    }

    private static BitmapSource? Decode(byte[] bytes, int decodeHeight)
    {
        try
        {
            // Read the header first: DecodePixelHeight alone would upscale small images.
            int sourceHeight;
            using (var probe = new MemoryStream(bytes))
                sourceHeight = BitmapDecoder.Create(probe, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None)
                    .Frames[0].PixelHeight;

            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = stream;
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (decodeHeight > 0 && sourceHeight > decodeHeight)
                image.DecodePixelHeight = decodeHeight;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "Image decode failed");
            return null;
        }
    }
}
