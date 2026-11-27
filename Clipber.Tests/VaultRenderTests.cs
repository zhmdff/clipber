using System.Windows;
using Clipber.Data;
using Clipber.Services;
using Clipber.ViewModels;
using Clipber.Views;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using ListBox = System.Windows.Controls.ListBox;

namespace Clipber.Tests;

[Collection("Wpf")]
public class VaultRenderTests : IDisposable
{
    private readonly WpfFixture _wpf;
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly VaultViewModel _vm;

    public VaultRenderTests(WpfFixture wpf)
    {
        _wpf = wpf;
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        var sample = PopupRenderTests.Sample(60);
        foreach (var entry in sample) entry.Id = 0;
        _db.ClipEntries.AddRange(sample);
        _db.SaveChanges();
        var storage = new StorageService(_db);
        _vm = new VaultViewModel(storage, new ClipSearchService(storage), new ExportService());
        _vm.ReloadAsync().GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    /// <summary>Visible buttons that stick out of the window horizontally or vertically.</summary>
    private static List<string> Clipped(FrameworkElement root)
        => WpfFixture.Descendants<ButtonBase>(root)
            .Where(b => b.IsVisibleInTree() && b.ActualWidth > 0)
            .Select(b => (Button: b, Bounds: b.TransformToAncestor(root)
                .TransformBounds(new Rect(0, 0, b.ActualWidth, b.ActualHeight))))
            .Where(x => !x.Button.IsInsideList())
            .Where(x => x.Bounds.Right > root.ActualWidth + 1 || x.Bounds.Bottom > root.ActualHeight + 1)
            .Select(x => $"{x.Button.Content ?? x.Button.ToolTip} {x.Bounds}")
            .ToList();

    [Theory]
    [InlineData("Light", 960, 640, false)]
    [InlineData("Dark", 960, 640, false)]
    [InlineData("Light", 900, 600, false)]
    [InlineData("Light", 899, 600, true)]
    [InlineData("Dark", 560, 440, true)]
    public void Vault_adapts_to_width_without_clipping(string theme, int width, int height, bool narrow)
        => _wpf.Invoke(() =>
        {
            Clipber.App.ApplyTheme(theme);
            _vm.Rows[0].IsSelected = true;
            _vm.PinnedOnly = false;
            var window = new VaultWindow(_vm);

            var root = WpfFixture.Layout(window, width, height);

            Assert.Equal(narrow, _vm.IsNarrow);
            var preview = (FrameworkElement)window.FindName("PreviewPane");
            Assert.Equal(!narrow, preview.IsVisibleInTree());
            Assert.Empty(Clipped(root));
            var list = (ListBox)window.FindName("ClipList");
            Assert.True(list.ActualHeight > 100, $"list height {list.ActualHeight}");
            WpfFixture.Snapshot(root, $"vault-{theme}-{width}");
        });

    [Theory]
    [InlineData(560, true)]
    [InlineData(960, false)]
    public void Rows_offer_a_preview_button_only_when_narrow(int width, bool expected) => _wpf.Invoke(() =>
    {
        Clipber.App.ApplyTheme("Light");
        var window = new VaultWindow(_vm);

        var root = WpfFixture.Layout(window, width, 600);

        var buttons = WpfFixture.Descendants<ButtonBase>(root)
            .Where(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Preview clip")
            .Where(b => b.IsVisibleInTree())
            .ToList();
        Assert.Equal(expected, buttons.Count > 0);
        if (expected)
        {
            Assert.All(buttons, b => Assert.Same(_vm.OpenPreviewCommand, b.Command));
            Assert.All(buttons, b => Assert.IsType<ClipRowViewModel>(b.CommandParameter));
        }
    });

    [Fact]
    public void Narrow_preview_and_filter_panel_fit_minimum_size() => _wpf.Invoke(() =>
    {
        Clipber.App.ApplyTheme("Light");
        var window = new VaultWindow(_vm);
        var root = WpfFixture.Layout(window, 560, 440);

        _vm.IsFilterPanelOpen = true;
        _vm.CaseSensitive = true;
        WpfFixture.Layout(window, 560, 440);
        Assert.Empty(Clipped(root));
        WpfFixture.Snapshot(root, "vault-filters-560");

        _vm.IsFilterPanelOpen = false;
        _vm.OpenPreviewCommand.Execute(null);
        WpfFixture.Layout(window, 560, 440);
        Assert.True(((FrameworkElement)window.FindName("PreviewPane")).IsVisibleInTree());
        Assert.False(((FrameworkElement)window.FindName("ClipList")).IsVisibleInTree());
        Assert.Empty(Clipped(root));
        WpfFixture.Snapshot(root, "vault-preview-560");
    });
}
