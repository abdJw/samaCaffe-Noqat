namespace SkyLoyalty.Data;

public sealed class DataCorruptException : Exception
{
    public string Path { get; }

    public DataCorruptException(string path, string message, Exception? inner = null)
        : base(message, inner)
    {
        Path = path;
    }
}
