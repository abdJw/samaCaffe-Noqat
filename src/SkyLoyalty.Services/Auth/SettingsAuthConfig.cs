using SkyLoyalty.Data;

namespace SkyLoyalty.Services.Auth;

public sealed class SettingsAuthConfig : IAuthConfig
{
    private readonly IJsonStore _store;

    public SettingsAuthConfig(IJsonStore store)
    {
        _store = store;
    }

    private AuthConfig? Auth => _store.LoadSettings().Auth;

    public UserAccount? Cashier => Auth?.Cashier;
    public UserAccount? Manager => Auth?.Manager;
    public string? ManagerPinHash => Auth?.ManagerPinHash;
    public string? ManagerPinSalt => Auth?.ManagerPinSalt;
}
