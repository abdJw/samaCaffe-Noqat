using System.IO;
using System.Text.Json;
using Serilog;
using SkyLoyalty.Data;
using SkyLoyalty.Services.Auth;

namespace SkyLoyalty.App.Services;

/// <summary>
/// On first run, create the data folder tree per PLAN.md §5.2, copy default
/// <c>rules.json</c> / <c>settings.json</c>, and seed default credentials
/// (cashier account, manager account, manager PIN). All defaults are logged
/// at WARN so the owner is prompted to change them from the Settings screen.
/// </summary>
public static class FirstRunBootstrap
{
    public const string DefaultManagerPin = "123456";
    public const string DefaultCashierUsername = "cashier";
    public const string DefaultCashierPassword = "cashier";
    public const string DefaultManagerUsername = "manager";
    public const string DefaultManagerPassword = "manager";

    public static Settings? SettingsSnapshot { get; private set; }

    public static void Run()
    {
        var settings = LoadOrDefaultSettings();
        SettingsSnapshot = settings;

        var store = new JsonStore(settings.DataRoot);
        store.EnsureLayout();

        var configDir = Path.Combine(settings.DataRoot, "config");
        var rulesDest = Path.Combine(configDir, "rules.json");
        var settingsDest = Path.Combine(configDir, "settings.json");
        CopyIfMissing("rules.json", rulesDest);
        CopyIfMissing("settings.json", settingsDest);

        var loaded = store.LoadSettings();
        var seededAny = false;
        var auth = loaded.Auth ?? new AuthConfig(null, null, null, null);

        if (auth.Manager is null)
        {
            var (h, s) = AuthService.HashCredential(DefaultManagerPassword);
            auth = auth with { Manager = new UserAccount(DefaultManagerUsername, h, s) };
            Log.Warning(
                "Seeded default manager login '{User}' / '{Password}' — change it immediately.",
                DefaultManagerUsername, DefaultManagerPassword);
            seededAny = true;
        }

        if (auth.Cashier is null)
        {
            var (h, s) = AuthService.HashCredential(DefaultCashierPassword);
            auth = auth with { Cashier = new UserAccount(DefaultCashierUsername, h, s) };
            Log.Warning(
                "Seeded default cashier login '{User}' / '{Password}' — change it immediately.",
                DefaultCashierUsername, DefaultCashierPassword);
            seededAny = true;
        }

        if (string.IsNullOrEmpty(auth.ManagerPinHash))
        {
            var (h, s) = AuthService.HashCredential(DefaultManagerPin);
            auth = auth with { ManagerPinHash = h, ManagerPinSalt = s };
            Log.Warning(
                "Seeded default manager PIN '{Pin}' — change it immediately from Settings.",
                DefaultManagerPin);
            seededAny = true;
        }

        if (seededAny)
        {
            var updated = loaded with { Auth = auth };
            WriteSettings(updated, settingsDest);
            SettingsSnapshot = updated;
        }
        else
        {
            SettingsSnapshot = loaded;
        }

        Log.Information("First-run bootstrap complete for {DataRoot}", settings.DataRoot);
    }

    private static Settings LoadOrDefaultSettings()
    {
        var packaged = Path.Combine(AppContext.BaseDirectory, "DefaultConfig", "settings.json");
        if (!File.Exists(packaged))
        {
            return new Settings(DataRoot: @"C:\SkyLoyalty\Data", ShopWaNumber: "+9627XXXXXXXX", BranchId: "sky-main");
        }

        var text = File.ReadAllText(packaged);
        return JsonSerializer.Deserialize<Settings>(text, JsonOpts)
               ?? new Settings(@"C:\SkyLoyalty\Data", "+9627XXXXXXXX", "sky-main");
    }

    private static void CopyIfMissing(string sourceFileName, string destinationPath)
    {
        if (File.Exists(destinationPath))
        {
            return;
        }

        var source = Path.Combine(AppContext.BaseDirectory, "DefaultConfig", sourceFileName);
        if (!File.Exists(source))
        {
            Log.Warning("DefaultConfig/{Source} missing; skipping bootstrap of {Dest}", sourceFileName, destinationPath);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        File.Copy(source, destinationPath);
        Log.Information("Bootstrapped {Dest} from packaged default", destinationPath);
    }

    private static void WriteSettings(Settings settings, string path)
    {
        var json = JsonSerializer.Serialize(settings, JsonOpts);
        File.WriteAllText(path, json);
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };
}
