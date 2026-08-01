using CommunityToolkit.Mvvm.ComponentModel;
using SkyLoyalty.Domain;

namespace SkyLoyalty.App.Infrastructure;

/// <summary>
/// Who is signed in at the counter. A successful login sets the role +
/// username; the manager PIN elevates for sensitive actions in-session.
/// </summary>
public sealed partial class SessionContext : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManager))]
    [NotifyPropertyChangedFor(nameof(IsCashier))]
    [NotifyPropertyChangedFor(nameof(IsLoggedIn))]
    [NotifyPropertyChangedFor(nameof(OperatorId))]
    private Role _role = Role.None;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoggedIn))]
    [NotifyPropertyChangedFor(nameof(OperatorId))]
    private string _loggedInUsername = string.Empty;

    /// <summary>Alias for compatibility with earlier code that read this name.</summary>
    public string OperatorLabel => LoggedInUsername;

    public bool IsManager => Role == Role.Manager;
    public bool IsCashier => Role is Role.Cashier or Role.Manager;
    public bool IsLoggedIn => Role != Role.None && !string.IsNullOrEmpty(LoggedInUsername);
    public string OperatorId => LoggedInUsername;

    public void SignIn(Role role, string username)
    {
        Role = role;
        LoggedInUsername = username;
    }

    /// <summary>
    /// Elevate an in-flight session from Cashier to Manager (via PIN).
    /// Keeps the current username.
    /// </summary>
    public void ElevateTo(Role role, string? label = null)
    {
        Role = role;
        if (!string.IsNullOrEmpty(label))
        {
            LoggedInUsername = label!;
        }
    }

    public void Reset()
    {
        Role = Role.None;
        LoggedInUsername = string.Empty;
    }
}
