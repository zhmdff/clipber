using System.Linq;
using System.Windows;
using Wpf.Ui.Controls;

namespace Clipber.Views;

public partial class InputDialog : FluentWindow
{
    public string Input => InputBox.Text;

    public InputDialog(string title, string prompt)
    {
        InitializeComponent();
        Title = title;
        Header.Title = title;
        PromptText.Text = prompt;

        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w != this);
        if (owner is not null)
            Owner = owner;
        else
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Loaded += (_, _) => InputBox.Focus();
    }

    private void OK_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
