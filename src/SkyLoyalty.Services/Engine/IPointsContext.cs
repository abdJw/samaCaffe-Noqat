using SkyLoyalty.Domain;

namespace SkyLoyalty.Services.Engine;

/// <summary>
/// Read-only view the pure <see cref="IPointsEngine"/> queries. A concrete
/// implementation is provided by the app on top of <c>JsonStore</c>; tests
/// use an in-memory version.
/// </summary>
public interface IPointsContext
{
    RuleSet Rules { get; }

    IReadOnlyList<PointEntry> LedgerFor(string customerId);
    Customer? FindCustomer(string customerId);
    IReadOnlyList<Customer> AllCustomers();
}
