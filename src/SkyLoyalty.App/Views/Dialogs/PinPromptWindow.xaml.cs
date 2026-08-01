using System.Windows;

namespace SkyLoyalty.App.Views.Dialogs;

public partial class PinPromptWindow : Window
{
    public string? Pin { get; private set; }

    public PinPromptWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Password.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Pin = Password.Password;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
