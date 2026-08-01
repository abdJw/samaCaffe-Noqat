namespace SkyLoyalty.Data;

/// <summary>
/// Thin abstraction over <see cref="File"/> and <see cref="Directory"/>
/// so the atomic-write path can be tested without touching disk.
/// </summary>
public interface IFileSystem
{
    bool FileExists(string path);
    bool DirectoryExists(string path);
    void CreateDirectory(string path);
    string ReadAllText(string path);
    void WriteAllText(string path, string contents);
    void Replace(string sourceFileName, string destinationFileName, string? destinationBackupFileName);
    void Delete(string path);
    Stream OpenAppend(string path);
    IEnumerable<string> ReadLines(string path);
}

internal sealed class DefaultFileSystem : IFileSystem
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
