using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clipber.Converters;
using Clipber.Models;
using Clipber.Services;
using Wpf.Ui.Controls;
using Xunit;

namespace Clipber.Tests;

public class IconAndThumbnailTests
{
    private static byte[] Png(int width, int height)
    {
        var stride = width * 4;
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null,
            new byte[stride * height], stride);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    [Theory]
    [InlineData(ClipType.Url, SymbolRegular.Link24)]
    [InlineData(ClipType.Email, SymbolRegular.Mail24)]
    [InlineData(ClipType.Code, SymbolRegular.Code24)]
    [InlineData(ClipType.Image, SymbolRegular.Image24)]
    [InlineData(ClipType.FilePath, SymbolRegular.Folder24)]
    [InlineData(ClipType.Text, SymbolRegular.TextDescription24)]
    [InlineData("not a type", SymbolRegular.Clipboard24)]
    public void Icon_maps_each_type(object value, SymbolRegular expected)
        => Assert.Equal(expected, new ClipTypeToIconConverter()
            .Convert(value, typeof(SymbolRegular), null!, CultureInfo.InvariantCulture));

    [Fact]
    public void Get_returns_same_instance_for_equal_content()
        => Assert.Same(ThumbnailCache.Get(Png(400, 400), 160), ThumbnailCache.Get(Png(400, 400), 160));

    [Fact]
    public void Get_scales_down_to_decode_height()
        => Assert.Equal(160, ThumbnailCache.Get(Png(400, 400), 160)!.PixelHeight);

    [Fact]
    public void Get_does_not_upscale()
        => Assert.Equal(20, ThumbnailCache.Get(Png(20, 20), 160)!.PixelHeight);

    [Fact]
    public void Get_returns_null_for_bad_input()
    {
        Assert.Null(ThumbnailCache.Get(Array.Empty<byte>(), 160));
        Assert.Null(ThumbnailCache.Get(new byte[] { 1, 2, 3 }, 160));
    }

    [Fact]
    public void Cache_is_bounded()
    {
        for (var i = 1; i <= 250; i++)
            ThumbnailCache.Get(Png(i, 3), 160);

        Assert.True(ThumbnailCache.Count <= ThumbnailCache.Capacity);
    }
}
