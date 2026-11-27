using System.Windows;
using Clipber.Models;
using UserControl = System.Windows.Controls.UserControl;

namespace Clipber.Views;

public partial class TypeFilterBar : UserControl
{
    public static readonly DependencyProperty SelectedTypeProperty = DependencyProperty.Register(
        nameof(SelectedType), typeof(ClipType?), typeof(TypeFilterBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public ClipType? SelectedType
    {
        get => (ClipType?)GetValue(SelectedTypeProperty);
        set => SetValue(SelectedTypeProperty, value);
    }

    public TypeFilterBar() => InitializeComponent();
}
