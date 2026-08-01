using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SkyLoyalty.Domain;

namespace SkyLoyalty.Data.Sqlite;

/// <summary>
/// SQLite-backed <see cref="IJsonStore"/>. Customers and the points ledger
/// live in <c>skyloyalty.db</c> under <see cref="DataRoot"/>; rules and
/// settings continue to live in <c>config\rules.json</c> and
/// <c>config\settings.json</c> so first-run bootstrap and the settings UI
/// keep working unchanged.
/// </summary>
public sealed class SqliteStore : IJsonStore, IDisposable
{
    public const string DatabaseFileName = "skyloyalty.db";

    private readonly DbContextOptions<SkyLoyaltyDbContext> _options;
    private readonly JsonStore _fileStore;
    private readonly string _dbPath;

    public string DataRoot { get; }

    private SqliteStore(string dataRoot, string dbPath, DbContextOptions<SkyLoyaltyDbContext> options)
    {
        DataRoot = dataRoot;
        _dbPath = dbPath;
        _options = options;
        _fileStore = new JsonStore(dataRoot);
    }

    /// <summary>
    /// Opens (or creates) <c>skyloyalty.db</c> under <paramref name="dataRoot"/>,
    /// applies WAL + synchronous=FULL pragmas, ensures the schema exists, and
    /// runs the one-shot JSON → SQLite migrator if legacy JSON files are found.
    /// </summary>
    public static SqliteStore Open(string dataRoot)
    {
        if (string.IsNullOrWhiteSpace(dataRoot))
        {
            throw new ArgumentException("Data root is required.", nameof(dataRoot));
        }

        Directory.CreateDirectory(dataRoot);
        var dbPath = Path.Combine(dataRoot, DatabaseFileName);
        var dbExistedBefore = File.Exists(dbPath);

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        }.ToString();

        var options = new DbContextOptionsBuilder<SkyLoyaltyDbContext>()
            .UseSqlite(connectionString)
            .Options;

        var store = new SqliteStore(dataRoot, dbPath, options);
        store.EnsureLayout();
        store.ApplyDurabilityPragmas();

        if (!dbExistedBefore)
        {
            JsonToSqliteMigrator.MigrateIfNeeded(store, dataRoot);
        }

        return store;
    }

    public void EnsureLayout()
    {
        _fileStore.EnsureLayout();
        using var ctx = new SkyLoyaltyDbContext(_options);
        ctx.Database.EnsureCreated();
    }

    private void ApplyDurabilityPragmas()
    {
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString());
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA foreign_keys=ON;";
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<Customer> LoadCustomers()
    {
        using var ctx = new SkyLoyaltyDbContext(_options);
        return ctx.Customers
            .AsNoTracking()
            .OrderBy(c => c.JoinedAt)
            .ToList()
            .Select(r => r.ToDomain())
            .ToList();
    }

    public void SaveCustomers(IReadOnlyList<Customer> customers)
    {
        if (customers is null) throw new ArgumentNullException(nameof(customers));

        using var ctx = new SkyLoyaltyDbContext(_options);
        using var tx = ctx.Database.BeginTransaction();

        var incoming = customers.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var existing = ctx.Customers.ToDictionary(c => c.Id, StringComparer.Ordinal);

        foreach (var (id, row) in existing)
        {
            if (!incoming.ContainsKey(id))
            {
                ctx.Customers.Remove(row);
            }
        }

        foreach (var c in customers)
        {
            if (existing.TryGetValue(c.Id, out var row))
            {
                row.Code = c.Code;
                row.Name = c.Name;
                row.Mobile = c.Mobile;
                row.JoinedAt = c.JoinedAt;
                row.ReferredBy = c.ReferredBy;
                row.Tier = (int)c.Tier;
                row.Active = c.Active;
            }
            else
            {
                ctx.Customers.Add(CustomerRow.FromDomain(c));
            }
        }

        ctx.SaveChanges();
        tx.Commit();
    }

    public void AppendLedger(PointEntry entry)
    {
        if (entry is null) throw new ArgumentNullException(nameof(entry));

        using var ctx = new SkyLoyaltyDbContext(_options);
        ctx.PointEntries.Add(PointEntryRow.FromDomain(entry));
        ctx.SaveChanges();
    }

    public IReadOnlyList<PointEntry> ReadLedgerMonth(int year, int month)
    {
        // JsonStore files entries by local wall-time month; match that so a
        // ledger read in August returns entries written in local August, even
        // if their UTC instant falls in July.
        var localZone = TimeZoneInfo.Local;
        var localStart = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var monthStart = new DateTimeOffset(localStart, localZone.GetUtcOffset(localStart));
        var localEnd = localStart.AddMonths(1);
        var monthEnd = new DateTimeOffset(localEnd, localZone.GetUtcOffset(localEnd));

        using var ctx = new SkyLoyaltyDbContext(_options);
        return ctx.PointEntries
            .AsNoTracking()
            .Where(e => e.Ts >= monthStart && e.Ts < monthEnd)
            .OrderBy(e => e.Ts)
            .ToList()
            .Select(r => r.ToDomain())
            .ToList();
    }

    public int DeleteCustomerAndEntries(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("Customer id is required.", nameof(customerId));
        }

        using var ctx = new SkyLoyaltyDbContext(_options);
        using var tx = ctx.Database.BeginTransaction();

        var removed = ctx.PointEntries
            .Where(e => e.CustomerId == customerId)
            .ExecuteDelete();

        tx.Commit();
        return removed;
    }

    public RuleSet LoadRules() => _fileStore.LoadRules();

    public void SaveRules(RuleSet rules) => _fileStore.SaveRules(rules);

    public Settings LoadSettings() => _fileStore.LoadSettings();

    public void Dispose()
    {
        // DbContext instances are per-operation; nothing to release here.
    }
}
