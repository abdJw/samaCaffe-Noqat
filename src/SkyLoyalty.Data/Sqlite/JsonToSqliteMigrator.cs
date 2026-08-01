using System.Globalization;

namespace SkyLoyalty.Data.Sqlite;

/// <summary>
/// One-shot importer that copies legacy <c>customers.json</c> and every
/// <c>ledger\*.jsonl</c> file from <see cref="IJsonStore.DataRoot"/> into the
/// SQLite database, then moves the legacy files into a timestamped
/// <c>_legacy-YYYYMMDD-HHmmss</c> subfolder so they're preserved but no longer
/// used. Runs only on the first launch after the database file is created.
/// </summary>
internal static class JsonToSqliteMigrator
{
    public static void MigrateIfNeeded(SqliteStore target, string dataRoot)
    {
        var customersPath = Path.Combine(dataRoot, "customers.json");
        var ledgerDir = Path.Combine(dataRoot, "ledger");

        var hasCustomers = File.Exists(customersPath);
        var hasLedger = Directory.Exists(ledgerDir)
                        && Directory.EnumerateFiles(ledgerDir, "*.jsonl").Any();

        if (!hasCustomers && !hasLedger)
        {
            return;
        }

        var source = new JsonStore(dataRoot);

        if (hasCustomers)
        {
            var customers = source.LoadCustomers();
            if (customers.Count > 0)
            {
                target.SaveCustomers(customers);
            }
        }

        if (hasLedger)
        {
            foreach (var file in Directory.EnumerateFiles(ledgerDir, "*.jsonl"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (!TryParseYearMonth(name, out var year, out var month))
                {
                    continue;
                }

                foreach (var entry in source.ReadLedgerMonth(year, month))
                {
                    target.AppendLedger(entry);
                }
            }
        }

        ArchiveLegacyFiles(dataRoot, hasCustomers ? customersPath : null, hasLedger ? ledgerDir : null);
    }

    private static bool TryParseYearMonth(string name, out int year, out int month)
    {
        year = month = 0;
        if (name.Length != 7 || name[4] != '-') return false;
        return int.TryParse(name.AsSpan(0, 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out year)
               && int.TryParse(name.AsSpan(5, 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out month)
               && month is >= 1 and <= 12;
    }

    private static void ArchiveLegacyFiles(string dataRoot, string? customersPath, string? ledgerDir)
    {
        var stamp = DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var archiveDir = Path.Combine(dataRoot, "_legacy-" + stamp);
        Directory.CreateDirectory(archiveDir);

        if (customersPath is not null && File.Exists(customersPath))
        {
            File.Move(customersPath, Path.Combine(archiveDir, "customers.json"));

            var backup = customersPath + ".backup";
            if (File.Exists(backup))
            {
                File.Move(backup, Path.Combine(archiveDir, "customers.json.backup"));
            }
        }

        if (ledgerDir is not null && Directory.Exists(ledgerDir))
        {
            Directory.Move(ledgerDir, Path.Combine(archiveDir, "ledger"));
        }
    }
}
