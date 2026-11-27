using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Wpf.Ui.Markup;
using Application = System.Windows.Application;

namespace Clipber.Tests;

/// <summary>
/// One STA thread with a plain Application holding the app's resources. Clipber.App is never
/// constructed: its startup would touch the user's real data.
/// </summary>
public sealed class WpfFixture
{
    private readonly Dispatcher _dispatcher;

    public WpfFixture()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ThemesDictionary());
            app.Resources.MergedDictionaries.Add(new ControlsDictionary());
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Clipber;component/Views/Shared.xaml")
            });
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = ready.Task.GetAwaiter().GetResult();
    }

    public void Invoke(Action action) => _dispatcher.Invoke(action);

    /// <summary>Lays out a window's content without showing it, so no focus is taken.</summary>
    public static FrameworkElement Layout(Window window, double width, double height)
    {
        var root = (FrameworkElement)window.Content;
        for (var pass = 0; pass < 2; pass++)
        {
            root.Measure(new System.Windows.Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }

        return root;
    }

    /// <summary>Writes a PNG when CLIPBER_RENDER_DIR is set, for visual review.</summary>
    public static void Snapshot(FrameworkElement root, string name)
    {
        var dir = Environment.GetEnvironmentVariable("CLIPBER_RENDER_DIR");
        if (string.IsNullOrEmpty(dir)) return;

        var size = new System.Windows.Size(root.ActualWidth, root.ActualHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((System.Windows.Media.Brush)Application.Current.FindResource("ApplicationBackgroundBrush"),
                null, new Rect(size));
            // Absolute viewbox: otherwise the brush re-centres whatever happens to be painted.
            dc.DrawRectangle(new VisualBrush(root) { Viewbox = new Rect(size), ViewboxUnits = BrushMappingMode.Absolute }, null, new Rect(size));
        }

        var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(dir);
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        encoder.Save(file);
    }

    public static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
}

internal static class VisualTreeExtensions
{
    /// <summary>IsVisible is always false offscreen, so walk the Visibility values instead.</summary>
    public static bool IsVisibleInTree(this DependencyObject element)
    {
        for (var node = element; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is UIElement { Visibility: not Visibility.Visible }) return false;
        }

        return true;
    }

    /// <summary>List content scrolls, so it may legitimately extend past the window.</summary>
    public static bool IsInsideList(this DependencyObject element)
    {
        for (var node = VisualTreeHelper.GetParent(element); node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is System.Windows.Controls.ScrollViewer) return true;
        }

        return false;
    }
}

[CollectionDefinition("Wpf")]
public sealed class WpfCollection : ICollectionFixture<WpfFixture>;
