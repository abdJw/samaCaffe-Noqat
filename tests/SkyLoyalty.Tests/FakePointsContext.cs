using SkyLoyalty.Domain;
using SkyLoyalty.Services.Engine;

namespace SkyLoyalty.Tests;

/// <summary>
/// In-memory <see cref="IPointsContext"/> for engine tests. Not thread-safe.
/// </summary>
internal sealed class FakePointsContext : IPointsContext
{
    private readonly Dictionary<string, List<PointEntry>> _ledger = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Customer> _customers = new(StringComparer.OrdinalIgnoreCase);

    public FakePointsContext(RuleSet rules)
    {
        Rules = rules;
    }

    public RuleSet Rules { get; }

    public IReadOnlyList<PointEntry> LedgerFor(string customerId)
        => _ledger.TryGetValue(customerId, out var list) ? list : Array.Empty<PointEntry>();

    public Customer? FindCustomer(string customerId)
        => _customers.TryGetValue(customerId, out var c) ? c : null;

    public IReadOnlyList<Customer> AllCustomers() => _customers.Values.ToList();

    public FakePointsContext WithCustomer(Customer c)
    {
        _customers[c.Id] = c;
        return this;
    }

    public FakePointsContext WithEntries(string customerId, params PointEntry[] entries)
    {
        if (!_ledger.TryGetValue(customerId, out var list))
        {
            list = new List<PointEntry>();
            _ledger[customerId] = list;
        }
        list.AddRange(entries);
        return this;
    }

    public static RuleSet DefaultRules() => new(
        Welcome: new WelcomeRule(30),
        Visit: new VisitRule(20, 180, 2),
        Invoice: new InvoiceRule(15.000m, 100),
        Referral: new ReferralRule(75),
        Redeem: new RedeemRule(100, 1000),
        Tiers: new Dictionary<string, int>
        {
            ["silver"] = 500,
            ["gold"] = 1500,
            ["platinum"] = 4000
        },
        Expiry: new ExpiryRule(12, 30));

    public static Customer Customer(string id, string? referredBy = null)
        => new(id, "SKY-" + id, "Test " + id, "+96279" + id.PadLeft(7, '0'),
               DateTimeOffset.UtcNow, referredBy, Tier.None, true);
}
