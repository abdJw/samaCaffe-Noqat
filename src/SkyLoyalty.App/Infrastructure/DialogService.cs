using System.Windows;
using SkyLoyalty.App.Views.Dialogs;

namespace SkyLoyalty.App.Infrastructure;

public sealed class DialogService : IDialogService
{
    public void Info(string title, string message)
        => System.Windows.MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public void Error(string title, string message)
        => System.Windows.MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);

    public bool Confirm(string title, string message)
        => System.Windows.MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public string? PromptPin(string title)
    {
        var win = new PinPromptWindow { Title = title, Owner = System.Windows.Application.Current.MainWindow };
        if (win.ShowDialog() == true)
        {
            return win.Pin;
        }
        return null;
    }

    public string? PromptText(string title, string prompt)
    {
        var win = new TextPromptWindow(title, prompt) { Owner = System.Windows.Application.Current.MainWindow };
        if (win.ShowDialog() == true)
        {
            return win.Value;
        }
        return null;
    }
}
