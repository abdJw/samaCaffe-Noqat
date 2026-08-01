using SkyLoyalty.Data;
using SkyLoyalty.Domain;
using SkyLoyalty.Services.Auth;

namespace SkyLoyalty.Tests;

public sealed class AuthServiceTests
{
    private sealed class InMemoryAuthConfig : IAuthConfig
    {
        public UserAccount? Cashier { get; set; }
        public UserAccount? Manager { get; set; }
        public string? ManagerPinHash { get; set; }
        public string? ManagerPinSalt { get; set; }
    }

    private static UserAccount NewAccount(string username, string password)
    {
        var (hash, salt) = AuthService.HashCredential(password);
        return new UserAccount(username, hash, salt);
    }

    // ---- PIN tests (manager elevation) ----

    [Fact]
    public void Correct_manager_pin_returns_Manager()
    {
        var (hash, salt) = AuthService.HashPin("1234");
        var config = new InMemoryAuthConfig { ManagerPinHash = hash, ManagerPinSalt = salt };
        var service = new AuthService(config);

        service.Authenticate("1234").Should().Be(Role.Manager);
    }

    [Fact]
    public void Wrong_pin_returns_None()
    {
        var (hash, salt) = AuthService.HashPin("1234");
        var config = new InMemoryAuthConfig { ManagerPinHash = hash, ManagerPinSalt = salt };
        var service = new AuthService(config);

        service.Authenticate("9999").Should().Be(Role.None);
    }

    [Fact]
    public void Empty_pin_returns_None()
    {
        var service = new AuthService(new InMemoryAuthConfig());
        service.Authenticate("").Should().Be(Role.None);
    }

    [Fact]
    public void HashCredential_produces_different_salts_for_same_input()
    {
        var (h1, s1) = AuthService.HashCredential("1234");
        var (h2, s2) = AuthService.HashCredential("1234");
        s1.Should().NotBe(s2);
        h1.Should().NotBe(h2);
    }

    // ---- Username + password tests (login) ----

    [Fact]
    public void Login_with_cashier_credentials_returns_Cashier()
    {
        var config = new InMemoryAuthConfig
        {
            Cashier = NewAccount("cashier", "s3cret"),
            Manager = NewAccount("manager", "boss")
        };
        var service = new AuthService(config);

        var result = service.Authenticate("cashier", "s3cret");
        result.Success.Should().BeTrue();
        result.Role.Should().Be(Role.Cashier);
        result.OperatorLabel.Should().Be("cashier");
    }

    [Fact]
    public void Login_with_manager_credentials_returns_Manager()
    {
        var config = new InMemoryAuthConfig
        {
            Cashier = NewAccount("cashier", "s3cret"),
            Manager = NewAccount("manager", "boss")
        };
        var service = new AuthService(config);

        var result = service.Authenticate("manager", "boss");
        result.Role.Should().Be(Role.Manager);
    }

    [Fact]
    public void Login_username_lookup_is_case_insensitive()
    {
        var config = new InMemoryAuthConfig
        {
            Manager = NewAccount("Manager", "boss")
        };
        var service = new AuthService(config);

        service.Authenticate("MANAGER", "boss").Role.Should().Be(Role.Manager);
    }

    [Fact]
    public void Login_wrong_username_returns_None()
    {
        var config = new InMemoryAuthConfig { Cashier = NewAccount("cashier", "s3cret") };
        var service = new AuthService(config);

        service.Authenticate("nobody", "s3cret").Role.Should().Be(Role.None);
    }

    [Fact]
    public void Login_wrong_password_returns_None()
    {
        var config = new InMemoryAuthConfig { Cashier = NewAccount("cashier", "s3cret") };
        var service = new AuthService(config);

        service.Authenticate("cashier", "wrong").Role.Should().Be(Role.None);
    }

    [Fact]
    public void Login_empty_credentials_return_None()
    {
        var service = new AuthService(new InMemoryAuthConfig());
        service.Authenticate("", "").Role.Should().Be(Role.None);
        service.Authenticate("cashier", "").Role.Should().Be(Role.None);
    }

    [Fact]
    public void PIN_and_password_paths_are_independent()
    {
        var (pinHash, pinSalt) = AuthService.HashPin("123456");
        var config = new InMemoryAuthConfig
        {
            Cashier = NewAccount("cashier", "s3cret"),
            ManagerPinHash = pinHash,
            ManagerPinSalt = pinSalt
        };
        var service = new AuthService(config);

        // Cashier login works despite no manager account.
        service.Authenticate("cashier", "s3cret").Role.Should().Be(Role.Cashier);
        // PIN elevation still works.
        service.Authenticate("123456").Should().Be(Role.Manager);
    }
}
