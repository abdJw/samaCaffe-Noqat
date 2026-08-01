using SkyLoyalty.Domain;

namespace SkyLoyalty.Services.Customers;

public interface ICustomerService
{
    Customer Register(string name, string mobile, string? referrerHint = null);
    Customer? FindByMobile(string mobile);
    Customer? FindByCode(string code);
    Customer? FindById(string id);
    IReadOnlyList<Customer> Search(string term, int limit = 20);
    IReadOnlyList<Customer> All();
    void Update(Customer customer);
    void Deactivate(string customerId);

    /// <summary>
    /// Removes the customer from <c>customers.json</c> and wipes all their
    /// ledger entries from the last 24 monthly files (atomic per file, with
    /// <c>.backup</c> retained). Returns the number of ledger lines removed.
    /// Also deletes the customer's QR PNG on disk (best effort).
    /// </summary>
    int HardDelete(string customerId);
}
