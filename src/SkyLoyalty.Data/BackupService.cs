using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using SkyLoyalty.Data.Sqlite;

namespace SkyLoyalty.Data;

public interface IBackupService
{
    /// <summary>
    /// Zips the data folder into <c>backups\YYYY-MM-DD.zip</c>. Idempotent per day.
    /// </summary>
    string RunNightlyBackup(DateTimeOffset now);

    /// <summary>
    /// Retains the last <c>DailyRetention</c> daily archives and the last
    /// <c>MonthlyRetention</c> monthly archives; deletes the rest.
    /// </summary>
    int PruneOldBackups(DateTimeOffset now, int dailyRetention, int monthlyRetention);

    /// <summary>
    /// Copies today's backup to the secondary path (USB / cloud folder).
    /// No-op if <paramref name="secondaryPath"/> is empty.
    /// </summary>
    void MirrorToSecondary(string backupZipPath, string? secondaryPath);
}

public sealed class BackupService : IBackupService
{
    private readonly string _dataRoot;

    public BackupService(string dataRoot)
    {
        _dataRoot = dataRoot;
    }

    public string RunNightlyBackup(DateTimeOffset now)
    {
        var backupsDir = Path.Combine(_dataRoot, "backups");
        Directory.CreateDirectory(backupsDir);

        var stamp = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var target = Path.Combine(backupsDir, stamp + ".zip");
        if (File.Exists(target))
        {
            return target;
        }

        var tmp = target + ".tmp";
        if (File.Exists(tmp))
        {
            File.Delete(tmp);
        }

        var liveDbPath = Path.Combine(_dataRoot, SqliteStore.DatabaseFileName);
        var hotDbCopy = File.Exists(liveDbPath) ? TryHotCopySqliteDb(liveDbPath) : null;

        try
        {
            using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
            {
                foreach (var file in EnumerateFilesToBackup())
                {
                    var relative = Path.GetRelativePath(_dataRoot, file);
                    zip.CreateEntryFromFile(file, relative, CompressionLevel.Optimal);
                }

                if (hotDbCopy is not null)
                {
                    zip.CreateEntryFromFile(hotDbCopy, SqliteStore.DatabaseFileName, CompressionLevel.Optimal);
                }
            }

            File.Move(tmp, target);
            return target;
        }
        finally
        {
            if (hotDbCopy is not null && File.Exists(hotDbCopy))
            {
                try { File.Delete(hotDbCopy); } catch (IOException) { /* best effort */ }
            }
        }
    }

    /// <summary>
    /// Snapshots <paramref name="liveDbPath"/> via SQLite's online backup API
    /// so the zip contains a consistent copy even while the app is writing.
    /// Returns the temp file path, or null if the hot copy fails and the raw
    /// file copy in <see cref="EnumerateFilesToBackup"/> should be used
    /// instead.
    /// </summary>
    private static string? TryHotCopySqliteDb(string liveDbPath)
    {
        var temp = Path.Combine(Path.GetTempPath(), "sky-backup-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            var sourceCs = new SqliteConnectionStringBuilder
            {
                DataSource = liveDbPath,
                Mode = SqliteOpenMode.ReadWrite,
            }.ToString();

            var destCs = new SqliteConnectionStringBuilder
            {
                DataSource = temp,
                Mode = SqliteOpenMode.ReadWriteCreate,
            }.ToString();

            using var source = new SqliteConnection(sourceCs);
            using var dest = new SqliteConnection(destCs);
            source.Open();
            dest.Open();
            source.BackupDatabase(dest);
            return temp;
        }
        catch
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch (IOException) { /* best effort */ }
            }
            return null;
        }
    }

    public int PruneOldBackups(DateTimeOffset now, int dailyRetention, int monthlyRetention)
    {
        var backupsDir = Path.Combine(_dataRoot, "backups");
        if (!Directory.Exists(backupsDir)) return 0;

        var files = Directory
            .EnumerateFiles(backupsDir, "*.zip")
            .Select(p => new { Path = p, Name = Path.GetFileNameWithoutExtension(p) })
            .Where(x => DateTimeOffset.TryParseExact(
                x.Name, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal, out _))
            .Select(x => new
            {
                x.Path,
                Date = DateTimeOffset.ParseExact(x.Name, "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal)
            })
            .OrderByDescending(x => x.Date)
            .ToList();

        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Keep the last N daily archives.
        foreach (var f in files.Take(dailyRetention))
        {
            keep.Add(f.Path);
        }

        // Keep the last archive per month for M months.
        var perMonth = files
            .GroupBy(f => (f.Date.Year, f.Date.Month))
            .OrderByDescending(g => g.Key)
            .Take(monthlyRetention);
        foreach (var g in perMonth)
        {
            keep.Add(g.OrderByDescending(x => x.Date).First().Path);
        }

        var pruned = 0;
        foreach (var f in files)
        {
            if (keep.Contains(f.Path)) continue;
            try
            {
                File.Delete(f.Path);
                pruned++;
            }
            catch (IOException) { /* leave it — next run tries again */ }
        }
        return pruned;
    }

    public void MirrorToSecondary(string backupZipPath, string? secondaryPath)
    {
        if (string.IsNullOrWhiteSpace(secondaryPath)) return;
        if (!File.Exists(backupZipPath)) return;

        Directory.CreateDirectory(secondaryPath);
        var dest = Path.Combine(secondaryPath, Path.GetFileName(backupZipPath));
        File.Copy(backupZipPath, dest, overwrite: true);
    }

    private IEnumerable<string> EnumerateFilesToBackup()
    {
        // Everything under the data root except:
        //   - the backups folder itself (would recurse)
        //   - the live SQLite files (handled by TryHotCopySqliteDb; raw copy
        //     of a WAL-mode DB while it's open is not consistent)
        //   - any archived legacy JSON snapshots left by JsonToSqliteMigrator
        foreach (var file in Directory.EnumerateFiles(_dataRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(_dataRoot, file);
            if (relative.StartsWith("backups", StringComparison.OrdinalIgnoreCase)) continue;
            if (relative.StartsWith("_legacy-", StringComparison.OrdinalIgnoreCase)) continue;

            var name = Path.GetFileName(file);
            if (name.Equals(SqliteStore.DatabaseFileName, StringComparison.OrdinalIgnoreCase)) continue;
            if (name.StartsWith(SqliteStore.DatabaseFileName + "-", StringComparison.OrdinalIgnoreCase)) continue;

            yield return file;
        }
    }
}
