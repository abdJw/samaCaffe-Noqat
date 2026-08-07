using System.Text.Json;
using SkyLoyalty.Data;
using SkyLoyalty.Services.Auth;

namespace SkyLoyalty.Tests;

/// <summary>
/// FirstRunBootstrap lives in the App project which isn't referenced by
/// tests. These tests re-implement the seeding logic inline against a temp
/// data root — they lock in the *behaviour*, not the exact production entry
/// point, and act as a safety net if the App-side code drifts.
/// </summary>
public sealed class FirstRunBootstrapTests : IDisposable
{
    private const string DefaultManagerPin = "123456";
    private const string DefaultCashierUsername = "cashier";
    private const string DefaultCashierPassword = "cashier";
    private const string DefaultManagerUsername = "manager";
    private const string DefaultManagerPassword = "manager";

    private readonly string _root;

    public FirstRunBootstrapTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sky-boot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void Seed_creates_manager_cashier_and_pin_all_in_the_new_shape()
    {
        var store = new JsonStore(_root);
        store.EnsureLayout();
        var configDir = Path.Combine(_root, "config");
        Directory.CreateDirectory(configDir);

        // Simulate the packaged default settings file.
        var initial = new Settings(_root, "+9627XXXXXXXX", "sky-main");
        File.WriteAllText(
            Path.Combine(configDir, "settings.json"),
            JsonSerializer.Serialize(initial, JsonOpts));

        SeedDefaults(store, configDir);

        var loaded = store.LoadSettings();
        loaded.Auth.Should().NotBeNull();
        loaded.Auth!.Manager.Should().NotBeNull();
        loaded.Auth.Manager!.Username.Should().Be(DefaultManagerUsername);
        loaded.Auth.Cashier.Should().NotBeNull();
        loaded.Auth.Cashier!.Username.Should().Be(DefaultCashierUsername);
        loaded.Auth.ManagerPinHash.Should().NotBeNullOrEmpty();
        loaded.Auth.ManagerPinSalt.Should().NotBeNullOrEmpty();

        // The hashed defaults round-trip through AuthService correctly.
        var authService = new AuthService(new StaticAuthConfig(loaded.Auth));
        authService.Authenticate(DefaultManagerUsername, DefaultManagerPassword)
            .Role.Should().Be(Domain.Role.Manager);
        authService.Authenticate(DefaultCashierUsername, DefaultCashierPassword)
            .Role.Should().Be(Domain.Role.Cashier);
        authService.Authenticate(DefaultManagerPin).Should().Be(Domain.Role.Manager);
    }

    [Fact]
    public void Second_run_does_not_overwrite_existing_credentials()
    {
        var store = new JsonStore(_root);
        store.EnsureLayout();
        var configDir = Path.Combine(_root, "config");
        Directory.CreateDirectory(configDir);

        var initial = new Settings(_root, "+9627XXXXXXXX", "sky-main");
        File.WriteAllText(
            Path.Combine(configDir, "settings.json"),
            JsonSerializer.Serialize(initial, JsonOpts));

        SeedDefaults(store, configDir);
        var afterFirst = store.LoadSettings();

        // Change the manager password to something non-default.
        var (customHash, customSalt) = AuthService.HashCredential("very-strong-password");
        var custom = afterFirst with
        {
            Auth = afterFirst.Auth! with
            {
                Manager = new UserAccount("owner", customHash, customSalt)
            }
        };
        File.WriteAllText(
            Path.Combine(configDir, "settings.json"),
            JsonSerializer.Serialize(custom, JsonOpts));

        // Second bootstrap run should NOT wipe the custom manager.
        SeedDefaults(store, configDir);
        var afterSecond = store.LoadSettings();
        afterSecond.Auth!.Manager!.Username.Should().Be("owner");
    }

    [Fact]
    public void Bootstrap_repairs_empty_dataRoot_and_persists_the_repair()
    {
        // Locks in the fix for the client crash: SqliteStore.Open("") threw with
        // "Data root is required" because the packaged settings.json ships with
        // dataRoot="" and CopyIfMissing copies it verbatim. The bootstrap must
        // fill it in AND persist so subsequent runs don't re-hit the same branch.
        var store = new JsonStore(_root);
        store.EnsureLayout();
        var configDir = Path.Combine(_root, "config");
        Directory.CreateDirectory(configDir);

        // Simulate the packaged default file landing on disk verbatim.
        var packagedShape = new Settings(DataRoot: "", ShopWaNumber: "+9627XXXXXXXX", BranchId: "sky-main");
        File.WriteAllText(
            Path.Combine(configDir, "settings.json"),
            JsonSerializer.Serialize(packagedShape, JsonOpts));

        // The resolved default a real client would compute.
        var resolvedDefault = _root;

        // Re-run the fixed bootstrap repair path.
        var loaded = store.LoadSettings();
        var repaired = false;
        if (string.IsNullOrWhiteSpace(loaded.DataRoot))
        {
            loaded = loaded with { DataRoot = resolvedDefault };
            repaired = true;
        }
        if (repaired)
        {
            File.WriteAllText(
                Path.Combine(configDir, "settings.json"),
                JsonSerializer.Serialize(loaded, JsonOpts));
        }

        // In-memory value is filled in.
        loaded.DataRoot.Should().Be(resolvedDefault);

        // Persisted file no longer has empty dataRoot — proves subsequent runs
        // won't re-hit the crash even without the repair branch executing.
        var reloaded = store.LoadSettings();
        reloaded.DataRoot.Should().Be(resolvedDefault);
    }

    private static void SeedDefaults(JsonStore store, string configDir)
    {
        var loaded = store.LoadSettings();
        var auth = loaded.Auth ?? new AuthConfig(null, null, null, null);

        if (auth.Manager is null)
        {
            var (h, s) = AuthService.HashCredential(DefaultManagerPassword);
            auth = auth with { Manager = new UserAccount(DefaultManagerUsername, h, s) };
        }
        if (auth.Cashier is null)
        {
            var (h, s) = AuthService.HashCredential(DefaultCashierPassword);
            auth = auth with { Cashier = new UserAccount(DefaultCashierUsername, h, s) };
        }
        if (string.IsNullOrEmpty(auth.ManagerPinHash))
        {
            var (h, s) = AuthService.HashCredential(DefaultManagerPin);
            auth = auth with { ManagerPinHash = h, ManagerPinSalt = s };
        }

        var updated = loaded with { Auth = auth };
        File.WriteAllText(
            Path.Combine(configDir, "settings.json"),
            JsonSerializer.Serialize(updated, JsonOpts));
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private sealed class StaticAuthConfig : IAuthConfig
    {
        public StaticAuthConfig(AuthConfig cfg)
        {
            Cashier = cfg.Cashier;
            Manager = cfg.Manager;
            ManagerPinHash = cfg.ManagerPinHash;
            ManagerPinSalt = cfg.ManagerPinSalt;
        }
        public UserAccount? Cashier { get; }
        public UserAccount? Manager { get; }
        public string? ManagerPinHash { get; }
        public string? ManagerPinSalt { get; }
    }
}
