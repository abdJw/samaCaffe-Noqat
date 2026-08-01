using System.Globalization;
using System.IO.Compression;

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

        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var file in EnumerateFilesToBackup())
            {
                var relative = Path.GetRelativePath(_dataRoot, file);
                zip.CreateEntryFromFile(file, relative, CompressionLevel.Optimal);
            }
        }

        File.Move(tmp, target);
        return target;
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
        // Everything under the data root except the backups folder itself.
        foreach (var file in Directory.EnumerateFiles(_dataRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(_dataRoot, file);
            if (relative.StartsWith("backups", StringComparison.OrdinalIgnoreCase)) continue;
            yield return file;
        }
    }
}
