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

        // The packaged settings.json ships with dataRoot="" (meaning "resolve per-user
        // at runtime"). CopyIfMissing writes it verbatim, so the persisted file on disk
        // starts with an empty dataRoot too. Repair it here and force-persist so DI can
        // resolve SqliteStore, and so subsequent runs don't re-hit this branch.
        var repairedDataRoot = false;
        if (string.IsNullOrWhiteSpace(loaded.DataRoot))
        {
            loaded = loaded with { DataRoot = settings.DataRoot };
            repairedDataRoot = true;
        }

        var seededAny = repairedDataRoot;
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

        Log.Information("First-run bootstrap complete for {DataRoot}", SettingsSnapshot!.DataRoot);
    }

    private static Settings LoadOrDefaultSettings()
    {
        // Existing installs kept their data at C:\SkyLoyalty\Data — adopt it
        // as-is so we don't strand their customers/credentials in a folder we
        // stopped reading. New installs get %LOCALAPPDATA%\SkyLoyalty\Data,
        // which is always writable per-user and fixes the silent save-fail
        // that motivated the SQLite move.
        var legacyDataRoot = @"C:\SkyLoyalty\Data";
        var legacySettingsPath = Path.Combine(legacyDataRoot, "config", "settings.json");
        if (File.Exists(legacySettingsPath))
        {
            try
            {
                var legacyText = File.ReadAllText(legacySettingsPath);
                var legacy = JsonSerializer.Deserialize<Settings>(legacyText, JsonOpts);
                if (legacy is not null)
                {
                    return legacy;
                }
            }
            catch (JsonException)
            {
                // Fall through to the packaged default if the legacy file is broken.
            }
        }

        var defaultDataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SkyLoyalty", "Data");

        var packaged = Path.Combine(AppContext.BaseDirectory, "DefaultConfig", "settings.json");
        if (!File.Exists(packaged))
        {
            return new Settings(defaultDataRoot, "+9627XXXXXXXX", "sky-main");
        }

        var text = File.ReadAllText(packaged);
        var parsed = JsonSerializer.Deserialize<Settings>(text, JsonOpts)
                     ?? new Settings(defaultDataRoot, "+9627XXXXXXXX", "sky-main");

        // Empty DataRoot in the packaged template means "use the per-user default".
        if (string.IsNullOrWhiteSpace(parsed.DataRoot))
        {
            parsed = parsed with { DataRoot = defaultDataRoot };
        }

        return parsed;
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
