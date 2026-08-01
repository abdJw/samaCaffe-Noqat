using SkyLoyalty.Domain;

namespace SkyLoyalty.Data.Sqlite;

internal sealed class PointEntryRow
{
    public long RowId { get; set; }
    public DateTimeOffset Ts { get; set; }
    public string CustomerId { get; set; } = string.Empty;
    public int Type { get; set; }
    public int Points { get; set; }
    public decimal? Invoice { get; set; }
    public string Operator { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;

    public PointEntry ToDomain() => new(
        Ts: Ts,
        CustomerId: CustomerId,
        Type: (EntryType)Type,
        Points: Points,
        Invoice: Invoice,
        Operator: Operator,
        Note: Note);

    public static PointEntryRow FromDomain(PointEntry e) => new()
    {
        Ts = e.Ts,
        CustomerId = e.CustomerId,
        Type = (int)e.Type,
        Points = e.Points,
        Invoice = e.Invoice,
        Operator = e.Operator,
        Note = e.Note,
    };
}
