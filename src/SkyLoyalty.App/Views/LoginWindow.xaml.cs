using System.Windows;
using System.Windows.Controls;
using SkyLoyalty.App.ViewModels;

namespace SkyLoyalty.App.Views;

public partial class LoginWindow : Window
{
    private readonly LoginViewModel _vm;

    public LoginWindow(LoginViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        vm.LoginSucceeded += (_, _) => { DialogResult = true; Close(); };
        Loaded += (_, _) => UsernameBox.Focus();
    }

    private void PasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox pb)
        {
            _vm.Password = pb.Password;
        }
    }
}
