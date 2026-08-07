using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SkyLoyalty.Domain;

namespace SkyLoyalty.Data;

public sealed class JsonStore : IJsonStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private static readonly JsonSerializerOptions LedgerLineOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly IFileSystem _fs;
    public string DataRoot { get; }

    public JsonStore(string dataRoot) : this(dataRoot, new DefaultFileSystem()) { }

    public JsonStore(string dataRoot, IFileSystem fileSystem)
    {
        DataRoot = dataRoot;
        _fs = fileSystem;
    }

    private string CustomersPath => Path.Combine(DataRoot, "customers.json");
    private string LedgerDir => Path.Combine(DataRoot, "ledger");
    private string ConfigDir => Path.Combine(DataRoot, "config");
    private string SnapshotsDir => Path.Combine(DataRoot, "snapshots");
    private string QrDir => Path.Combine(DataRoot, "qr");
    private string BackupsDir => Path.Combine(DataRoot, "backups");
    private string RulesPath => Path.Combine(ConfigDir, "rules.json");
    private string SettingsPath => Path.Combine(ConfigDir, "settings.json");

    public void EnsureLayout()
    {
        _fs.CreateDirectory(DataRoot);
        _fs.CreateDirectory(LedgerDir);
        _fs.CreateDirectory(ConfigDir);
        _fs.CreateDirectory(SnapshotsDir);
        _fs.CreateDirectory(QrDir);
        _fs.CreateDirectory(BackupsDir);
    }

    public IReadOnlyList<Customer> LoadCustomers()
    {
        if (!_fs.FileExists(CustomersPath))
        {
            return Array.Empty<Customer>();
        }

        try
        {
            var text = _fs.ReadAllText(CustomersPath);
            return JsonSerializer.Deserialize<List<Customer>>(text, JsonOptions) ?? new List<Customer>();
        }
        catch (JsonException ex)
        {
            // §5.4 rule #5 — fall back to .backup, or surface a typed error.
            var backup = CustomersPath + ".backup";
            if (_fs.FileExists(backup))
            {
                var text = _fs.ReadAllText(backup);
                return JsonSerializer.Deserialize<List<Customer>>(text, JsonOptions) ?? new List<Customer>();
            }

            throw new DataCorruptException(CustomersPath, "customers.json failed to parse and no backup is available.", ex);
        }
    }

    public void SaveCustomers(IReadOnlyList<Customer> customers)
    {
        _fs.CreateDirectory(DataRoot);

        var json = JsonSerializer.Serialize(customers, JsonOptions);
        var tmp = CustomersPath + ".tmp";
        var backup = CustomersPath + ".backup";

        _fs.WriteAllText(tmp, json);
        _fs.Replace(tmp, CustomersPath, backup);
    }

    public void AppendLedger(PointEntry entry)
    {
        _fs.CreateDirectory(LedgerDir);
        var path = LedgerPathFor(entry.Ts);
        var line = JsonSerializer.Serialize(entry, LedgerLineOptions) + "\n";
        var bytes = Encoding.UTF8.GetBytes(line);

        using var stream = _fs.OpenAppend(path);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
        if (stream is FileStream fs)
        {
            fs.Flush(flushToDisk: true);
        }
    }

    public IReadOnlyList<PointEntry> ReadLedgerMonth(int year, int month)
    {
        var path = LedgerPathFor(year, month);
        if (!_fs.FileExists(path))
        {
            return Array.Empty<PointEntry>();
        }

        var entries = new List<PointEntry>();
        foreach (var line in _fs.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                var entry = JsonSerializer.Deserialize<PointEntry>(line, LedgerLineOptions);
                if (entry is not null)
                {
                    entries.Add(entry);
                }
            }
            catch (JsonException)
            {
                // A partial trailing line from a crashed write is expected at most
                // once per file (§5.4 rule #3). Stop reading rather than throwing —
                // rebuild is the operator's fallback.
                break;
            }
        }

        return entries;
    }

    public RuleSet LoadRules()
    {
        if (!_fs.FileExists(RulesPath))
        {
            throw new DataCorruptException(RulesPath, "rules.json is missing. First-run bootstrap should have created it.");
        }

        var text = _fs.ReadAllText(RulesPath);
        var parsed = JsonSerializer.Deserialize<RuleSet>(text, JsonOptions)
                    ?? throw new DataCorruptException(RulesPath, "rules.json parsed as null.");

        // Legacy rules.json files may be missing sub-rules that were added or
        // renamed in the rebuild (e.g. no "welcome" key at all — deserialises
        // to null and NREs on first read). Fill any missing section with a
        // zero-valued default so the app boots and the operator can Reset to
        // Defaults from the Rules screen.
        return parsed with
        {
            Welcome = parsed.Welcome ?? new WelcomeRule(0),
            Visit = parsed.Visit ?? new VisitRule(0, 0, 0),
            Invoice = parsed.Invoice ?? new InvoiceRule(0m, 0),
            Referral = parsed.Referral ?? new ReferralRule(0),
            Redeem = parsed.Redeem ?? new RedeemRule(0, 0),
            Tiers = parsed.Tiers ?? new Dictionary<string, int>(),
            Expiry = parsed.Expiry ?? new ExpiryRule(0, 0),
        };
    }

    public void SaveRules(RuleSet rules)
    {
        if (rules is null) throw new ArgumentNullException(nameof(rules));
        _fs.CreateDirectory(ConfigDir);

        var json = JsonSerializer.Serialize(rules, JsonOptions);
        var tmp = RulesPath + ".tmp";
        var backup = RulesPath + ".backup";

        _fs.WriteAllText(tmp, json);
        _fs.Replace(tmp, RulesPath, backup);
    }

    public int DeleteCustomerAndEntries(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("Customer id is required.", nameof(customerId));
        }

        var removed = 0;
        var now = DateTimeOffset.Now;

        // Scan the same 24-month window the engine's StoreBackedPointsContext uses.
        for (var i = 0; i < 24; i++)
        {
            var when = now.AddMonths(-i);
            var path = LedgerPathFor(when.Year, when.Month);
            if (!_fs.FileExists(path)) continue;

            var kept = new List<string>();
            var removedThisFile = 0;
            foreach (var line in _fs.ReadLines(path))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    kept.Add(line);
                    continue;
                }

                try
                {
                    var entry = JsonSerializer.Deserialize<PointEntry>(line, LedgerLineOptions);
                    if (entry is not null && string.Equals(entry.CustomerId, customerId, StringComparison.OrdinalIgnoreCase))
                    {
                        removedThisFile++;
                        continue;
                    }
                }
                catch (JsonException)
                {
                    // Partial trailing line — drop it (a crashed write left it).
                    continue;
                }

                kept.Add(line);
            }

            if (removedThisFile == 0) continue;

            // Atomic rewrite: tmp → Replace(tmp, target, backup).
            var tmp = path + ".tmp";
            var backup = path + ".backup";
            var rebuilt = string.Join("\n", kept);
            if (kept.Count > 0)
            {
                rebuilt += "\n";
            }
            _fs.WriteAllText(tmp, rebuilt);
            _fs.Replace(tmp, path, backup);

            removed += removedThisFile;
        }

        return removed;
    }

    public Settings LoadSettings()
    {
        if (!_fs.FileExists(SettingsPath))
        {
            throw new DataCorruptException(SettingsPath, "settings.json is missing. First-run bootstrap should have created it.");
        }

        var text = _fs.ReadAllText(SettingsPath);
        return JsonSerializer.Deserialize<Settings>(text, JsonOptions)
               ?? throw new DataCorruptException(SettingsPath, "settings.json parsed as null.");
    }

    private string LedgerPathFor(DateTimeOffset ts) => LedgerPathFor(ts.Year, ts.Month);

    private string LedgerPathFor(int year, int month)
        => Path.Combine(LedgerDir, string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}.jsonl"));
}
