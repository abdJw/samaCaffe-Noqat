using System.Windows;

namespace SkyLoyalty.App.Views.Dialogs;

public partial class TextPromptWindow : Window
{
    public string? Value { get; private set; }

    public TextPromptWindow(string title, string prompt)
    {
        InitializeComponent();
        Title = title;
        Prompt.Text = prompt;
        Loaded += (_, _) => Input.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Value = Input.Text;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
