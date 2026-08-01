using SkyLoyalty.Domain;

namespace SkyLoyalty.Data.Sqlite;

internal sealed class CustomerRow
{
    public string Id { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    public DateTimeOffset JoinedAt { get; set; }
    public string? ReferredBy { get; set; }
    public int Tier { get; set; }
    public bool Active { get; set; }

    public Customer ToDomain() => new(
        Id: Id,
        Code: Code,
        Name: Name,
        Mobile: Mobile,
        JoinedAt: JoinedAt,
        ReferredBy: ReferredBy,
        Tier: (Tier)Tier,
        Active: Active);

    public static CustomerRow FromDomain(Customer c) => new()
    {
        Id = c.Id,
        Code = c.Code,
        Name = c.Name,
        Mobile = c.Mobile,
        JoinedAt = c.JoinedAt,
        ReferredBy = c.ReferredBy,
        Tier = (int)c.Tier,
        Active = c.Active,
    };
}
