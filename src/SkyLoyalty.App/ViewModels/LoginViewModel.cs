using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.Services;

namespace SkyLoyalty.App.ViewModels;

public sealed partial class LoginViewModel : ObservableObject
{
    private readonly IAuthService _auth;
    private readonly SessionContext _session;

    public LoginViewModel(IAuthService auth, SessionContext session)
    {
        _auth = auth;
        _session = session;
    }

    [ObservableProperty] private string _username = string.Empty;
    [ObservableProperty] private string _password = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>Set by the LoginWindow to true when auth succeeds.</summary>
    public bool Succeeded { get; private set; }

    /// <summary>Fires when the window should close with success.</summary>
    public event EventHandler? LoginSucceeded;

    [RelayCommand]
    private void Submit()
    {
        ErrorMessage = null;
        var result = _auth.Authenticate(Username?.Trim() ?? string.Empty, Password ?? string.Empty);
        if (!result.Success)
        {
            ErrorMessage = "اسم المستخدم أو كلمة المرور غير صحيحة.";
            Log.Warning("Failed login attempt for user {User}", Username);
            return;
        }

        _session.SignIn(result.Role, result.OperatorLabel);
        Log.Information("Login: {User} as {Role}", result.OperatorLabel, result.Role);
        Succeeded = true;
        LoginSucceeded?.Invoke(this, EventArgs.Empty);
    }
}
