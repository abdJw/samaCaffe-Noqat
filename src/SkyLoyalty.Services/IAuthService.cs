using SkyLoyalty.Domain;
using SkyLoyalty.Services.Auth;

namespace SkyLoyalty.Services;

public interface IAuthService
{
    /// <summary>Login by username + password.</summary>
    LoginResult Authenticate(string username, string password);

    /// <summary>Manager PIN — used only for in-session elevation.</summary>
    Role Authenticate(string pin);
}
