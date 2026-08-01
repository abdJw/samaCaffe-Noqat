using SkyLoyalty.Data;
using SkyLoyalty.Domain;

namespace SkyLoyalty.Services.Engine;

/// <summary>
/// Adapts <see cref="IJsonStore"/> to <see cref="IPointsContext"/>. Loads a
/// full snapshot per constructor call so callers can build a fresh engine
/// per operation and keep the engine methods pure.
/// </summary>
public sealed class StoreBackedPointsContext : IPointsContext
{
    private readonly IJsonStore _store;
    private readonly Dictionary<string, List<PointEntry>> _byCustomer;
    private readonly Dictionary<string, Customer> _byId;

    public StoreBackedPointsContext(IJsonStore store)
    {
        _store = store;
        Rules = store.LoadRules();

        _byId = store.LoadCustomers().ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        _byCustomer = new Dictionary<string, List<PointEntry>>(StringComparer.OrdinalIgnoreCase);

        // Read the last 24 months of ledger — enough to compute balance and expiry.
        var now = DateTimeOffset.Now;
        for (var i = 0; i < 24; i++)
        {
            var when = now.AddMonths(-i);
            foreach (var entry in store.ReadLedgerMonth(when.Year, when.Month))
            {
                if (!_byCustomer.TryGetValue(entry.CustomerId, out var list))
                {
                    list = new List<PointEntry>();
                    _byCustomer[entry.CustomerId] = list;
                }
                list.Add(entry);
            }
        }
    }

    public RuleSet Rules { get; }

    public IReadOnlyList<PointEntry> LedgerFor(string customerId)
        => _byCustomer.TryGetValue(customerId, out var list) ? list : Array.Empty<PointEntry>();

    public Customer? FindCustomer(string customerId)
        => _byId.TryGetValue(customerId, out var c) ? c : null;

    public IReadOnlyList<Customer> AllCustomers()
        => _byId.Values.ToList();
}
