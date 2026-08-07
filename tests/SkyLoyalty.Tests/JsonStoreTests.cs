using System.Text;
using SkyLoyalty.Data;
using SkyLoyalty.Domain;

namespace SkyLoyalty.Tests;

public sealed class JsonStoreTests : IDisposable
{
    private readonly string _root;

    public JsonStoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sky-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void AppendLedger_survives_partial_trailing_line()
    {
        // Simulates PLAN.md §5.4 rule #3: an append that crashed mid-write
        // leaves a partial trailing line. Reading the file back must recover
        // the intact entries and stop cleanly at the corrupt tail.
        var store = new JsonStore(_root);
        store.EnsureLayout();

        var now = new DateTimeOffset(2026, 8, 1, 18, 22, 4, TimeSpan.FromHours(3));
        var e1 = new PointEntry(now, "C000142", EntryType.Visit, 10, null, "cashier1", "");
        var e2 = new PointEntry(now.AddSeconds(1), "C000142", EntryType.Invoice, 24, 12.5m, "cashier1", "");

        store.AppendLedger(e1);
        store.AppendLedger(e2);

        // Simulate a torn write: append a partial (unterminated) JSON line.
        var ledgerPath = Path.Combine(_root, "ledger", "2026-08.jsonl");
        File.AppendAllText(ledgerPath, "{\"ts\":\"2026-08-01T18:22:06+03:00\",\"cid\":\"C000", Encoding.UTF8);

        var read = store.ReadLedgerMonth(2026, 8);

        read.Should().HaveCount(2);
        read[0].CustomerId.Should().Be("C000142");
        read[0].Type.Should().Be(EntryType.Visit);
        read[1].Points.Should().Be(24);
        read[1].Invoice.Should().Be(12.5m);
    }

    [Fact]
    public void SaveRules_atomic_write_leaves_backup_when_replace_fails()
    {
        // Mirrors the SaveCustomers test — the same tmp/backup dance protects rules.json.
        var fs = new ThrowingReplaceFileSystem();
        var store = new JsonStore(_root, fs);
        store.EnsureLayout();

        var first = new RuleSet(
            new WelcomeRule(30),
            new VisitRule(20, 180, 2),
            new InvoiceRule(15.000m, 100),
            new ReferralRule(75),
            new RedeemRule(100, 1000),
            new Dictionary<string, int> { ["silver"] = 500, ["gold"] = 1500, ["platinum"] = 4000 },
            new ExpiryRule(12, 30));

        // First save — no existing rules.json, so Replace falls back to Move.
        store.SaveRules(first);

        var second = first with { Visit = first.Visit with { Points = 25 } };
        fs.ThrowOnReplace = true;

        Assert.Throws<IOException>(() => store.SaveRules(second));

        // Prior good rules.json must remain untouched.
        var loaded = new JsonStore(_root).LoadRules();
        loaded.Visit.Points.Should().Be(20);
    }

    [Fact]
    public void LoadRules_reads_welcome_and_flat_invoice_threshold()
    {
        // Locks in the new-shape schema: welcome bonus, invoice threshold+bonus,
        // flat invitation points.
        var store = new JsonStore(_root);
        store.EnsureLayout();

        var json = """
            {
              "welcome":  { "points": 30 },
              "visit":    { "points": 20, "cooldownMinutes": 180, "maxPerDay": 2 },
              "invoice":  { "thresholdAmount": 15.000, "bonusPoints": 100 },
              "referral": { "points": 75 },
              "redeem":   { "pointsPerDinar": 100, "minRedeem": 1000 },
              "tiers":    { "silver": 500, "gold": 1500, "platinum": 4000 },
              "expiry":   { "months": 12, "warnDaysBefore": 30 }
            }
            """;
        var configDir = Path.Combine(_root, "config");
        Directory.CreateDirectory(configDir);
        File.WriteAllText(Path.Combine(configDir, "rules.json"), json);

        var loaded = store.LoadRules();

        loaded.Welcome.Points.Should().Be(30);
        loaded.Visit.Points.Should().Be(20);
        loaded.Invoice.ThresholdAmount.Should().Be(15.000m);
        loaded.Invoice.BonusPoints.Should().Be(100);
        loaded.Referral.Points.Should().Be(75);
        loaded.Redeem.PointsPerDinar.Should().Be(100);
        loaded.Redeem.MinRedeem.Should().Be(1000);
    }

    [Fact]
    public void DeleteCustomerAndEntries_filters_target_and_leaves_others_intact()
    {
        var store = new JsonStore(_root);
        store.EnsureLayout();

        // Use today's date but four fixed times inside the same month so the
        // test doesn't straddle a month boundary.
        var baseTs = new DateTimeOffset(DateTime.Today.AddHours(10), TimeSpan.FromHours(3));
        var target = "C000142";
        var other = "C000200";

        var entries = new[]
        {
            new PointEntry(baseTs,                 target, EntryType.Visit,   10, null,  "cashier", ""),
            new PointEntry(baseTs.AddMinutes(5),   other,  EntryType.Visit,   10, null,  "cashier", ""),
            new PointEntry(baseTs.AddMinutes(10),  target, EntryType.Invoice, 24, 12.5m, "cashier", ""),
            new PointEntry(baseTs.AddMinutes(15),  other,  EntryType.Invoice, 12, 6.0m,  "cashier", ""),
        };
        foreach (var e in entries) store.AppendLedger(e);

        var removed = store.DeleteCustomerAndEntries(target);

        removed.Should().Be(2);

        // Backup preserved
        var monthPath = Path.Combine(_root, "ledger", $"{baseTs:yyyy-MM}.jsonl");
        File.Exists(monthPath + ".backup").Should().BeTrue();

        // Current file contains only the other customer's entries
        var remaining = store.ReadLedgerMonth(baseTs.Year, baseTs.Month);
        remaining.Should().OnlyContain(e => e.CustomerId == other);
        remaining.Should().HaveCount(2);
    }

    [Fact]
    public void SaveCustomers_atomic_write_leaves_backup_when_replace_fails()
    {
        // Injects a filesystem that throws during Replace to prove the tmp/backup
        // dance in JsonStore preserves the prior good copy (§5.4 rule #1).
        var fs = new ThrowingReplaceFileSystem();
        var store = new JsonStore(_root, fs);
        store.EnsureLayout();

        var first = new[]
        {
            new Customer("C1", "SKY-A", "Ahmed", "+962700000001",
                DateTimeOffset.UtcNow, null, Tier.None, true)
        };
        // First write: no existing file — falls back to Move, succeeds.
        store.SaveCustomers(first);

        var second = new[]
        {
            new Customer("C2", "SKY-B", "Sara", "+962700000002",
                DateTimeOffset.UtcNow, null, Tier.None, true)
        };
        fs.ThrowOnReplace = true;

        Assert.Throws<IOException>(() => store.SaveCustomers(second));

        // Prior good customers.json must remain untouched on disk.
        var loaded = new JsonStore(_root).LoadCustomers();
        loaded.Should().ContainSingle(c => c.Id == "C1");
    }

    private sealed class ThrowingReplaceFileSystem : IFileSystem
    {
        private readonly IFileSystem _inner = new PassthroughDefaultFileSystem();
        public bool ThrowOnReplace { get; set; }

        public bool FileExists(string path) => _inner.FileExists(path);
        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);
        public void CreateDirectory(string path) => _inner.CreateDirectory(path);
        public string ReadAllText(string path) => _inner.ReadAllText(path);
        public void WriteAllText(string path, string contents) => _inner.WriteAllText(path, contents);
        public void Delete(string path) => _inner.Delete(path);
        public Stream OpenAppend(string path) => _inner.OpenAppend(path);
        public IEnumerable<string> ReadLines(string path) => _inner.ReadLines(path);

        public void Replace(string sourceFileName, string destinationFileName, string? destinationBackupFileName)
        {
            if (ThrowOnReplace)
            {
                throw new IOException("Simulated Replace failure");
            }

            _inner.Replace(sourceFileName, destinationFileName, destinationBackupFileName);
        }
    }

    /// <summary>
    /// Concrete <see cref="IFileSystem"/> for tests — mirrors the internal
    /// <c>DefaultFileSystem</c> which is not visible outside the Data project.
    /// </summary>
    private sealed class PassthroughDefaultFileSystem : IFileSystem
    {
        public bool FileExists(string path) => File.Exists(path);
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public void CreateDirectory(string path) => Directory.CreateDirectory(path);
        public string ReadAllText(string path) => File.ReadAllText(path);
        public void WriteAllText(string path, string contents) => File.WriteAllText(path, contents);

        public void Replace(string sourceFileName, string destinationFileName, string? destinationBackupFileName)
        {
            if (!File.Exists(destinationFileName))
            {
                File.Move(sourceFileName, destinationFileName);
                return;
            }

            File.Replace(sourceFileName, destinationFileName, destinationBackupFileName);
        }

        public void Delete(string path) => File.Delete(path);
        public Stream OpenAppend(string path)
            => new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        public IEnumerable<string> ReadLines(string path) => File.ReadLines(path);
    }
}
