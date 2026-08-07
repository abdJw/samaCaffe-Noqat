using SkyLoyalty.Data;
using SkyLoyalty.Domain;
using SkyLoyalty.Services.Utilities;

namespace SkyLoyalty.Services.Customers;

public sealed class DuplicateMobileException : Exception
{
    public string Mobile { get; }
    public DuplicateMobileException(string mobile)
        : base($"A customer with mobile {mobile} already exists.")
    {
        Mobile = mobile;
    }
}

public sealed class CustomerService : ICustomerService
{
    private readonly IJsonStore _store;
    private readonly object _lock = new();

    public CustomerService(IJsonStore store)
    {
        _store = store;
    }

    public Customer Register(string name, string mobile, string? referrerHint = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name is required.", nameof(name));
        }

        var normalizedMobile = MobileNormalizer.Normalize(mobile);

        lock (_lock)
        {
            var existing = _store.LoadCustomers();
            if (existing.Any(c => c.Mobile == normalizedMobile && c.Active))
            {
                throw new DuplicateMobileException(normalizedMobile);
            }

            string? referrerId = null;
            if (!string.IsNullOrWhiteSpace(referrerHint))
            {
                referrerId = ResolveReferrer(existing, referrerHint);
            }

            var customer = new Customer(
                Id: IdGenerator.NextCustomerId(existing.Count),
                Code: MakeUniqueCode(existing),
                Name: name.Trim(),
                Mobile: normalizedMobile,
                JoinedAt: DateTimeOffset.Now,
                ReferredBy: referrerId,
                Tier: Tier.None,
                Active: true);

            var updated = new List<Customer>(existing) { customer };
            _store.SaveCustomers(updated);

            var welcomePoints = _store.LoadRules().Welcome.Points;
            if (welcomePoints > 0)
            {
                _store.AppendLedger(new PointEntry(
                    DateTimeOffset.Now, customer.Id, EntryType.Welcome,
                    welcomePoints, null, "system", "welcome bonus"));
            }

            return customer;
        }
    }

    public Customer? FindByMobile(string mobile)
    {
        if (!MobileNormalizer.TryNormalize(mobile, out var normalized))
        {
            return null;
        }

        return _store.LoadCustomers().FirstOrDefault(c => c.Mobile == normalized && c.Active);
    }

    public Customer? FindByCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var trimmed = code.Trim();
        return _store.LoadCustomers().FirstOrDefault(
            c => string.Equals(c.Code, trimmed, StringComparison.OrdinalIgnoreCase) && c.Active);
    }

    public Customer? FindById(string id)
        => _store.LoadCustomers().FirstOrDefault(c => c.Id == id);

    public IReadOnlyList<Customer> Search(string term, int limit = 20)
    {
        if (string.IsNullOrWhiteSpace(term)) return Array.Empty<Customer>();
        var all = _store.LoadCustomers();

        // Try mobile normalisation first — fast exit.
        if (MobileNormalizer.TryNormalize(term, out var mob))
        {
            var exact = all.FirstOrDefault(c => c.Mobile == mob);
            if (exact is not null) return new[] { exact };
        }

        var results = new List<Customer>();
        foreach (var c in all)
        {
            if (!c.Active) continue;
            if (ArabicSearchNormalizer.Contains(c.Name, term)
                || c.Mobile.Contains(term, StringComparison.OrdinalIgnoreCase)
                || c.Code.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(c);
                if (results.Count >= limit) break;
            }
        }
        return results;
    }

    public IReadOnlyList<Customer> All() => _store.LoadCustomers();

    public void Update(Customer customer)
    {
        lock (_lock)
        {
            var all = _store.LoadCustomers().ToList();
            var idx = all.FindIndex(c => c.Id == customer.Id);
            if (idx < 0) throw new InvalidOperationException($"Customer {customer.Id} not found.");
            all[idx] = customer;
            _store.SaveCustomers(all);
        }
    }

    public void Deactivate(string customerId)
    {
        lock (_lock)
        {
            var all = _store.LoadCustomers().ToList();
            var idx = all.FindIndex(c => c.Id == customerId);
            if (idx < 0) return;
            all[idx] = all[idx] with { Active = false };
            _store.SaveCustomers(all);
        }
    }

    public int HardDelete(string customerId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException("Customer id is required.", nameof(customerId));
        }

        lock (_lock)
        {
            var all = _store.LoadCustomers().ToList();
            var idx = all.FindIndex(c => c.Id == customerId);
            if (idx < 0) return 0;

            all.RemoveAt(idx);
            _store.SaveCustomers(all);

            var linesRemoved = _store.DeleteCustomerAndEntries(customerId);

            // Best-effort QR delete — never fatal if the file's gone.
            try
            {
                var qrPath = System.IO.Path.Combine(_store.DataRoot, "qr", customerId + ".png");
                if (System.IO.File.Exists(qrPath))
                {
                    System.IO.File.Delete(qrPath);
                }
            }
            catch (System.IO.IOException) { /* ignored — surfaced by remaining file on disk */ }

            return linesRemoved;
        }
    }

    private static string? ResolveReferrer(IReadOnlyList<Customer> existing, string hint)
    {
        var trimmed = hint.Trim();
        // Match by code first (what the QR/print gives you), fall back to id.
        var byCode = existing.FirstOrDefault(c =>
            string.Equals(c.Code, trimmed, StringComparison.OrdinalIgnoreCase));
        if (byCode is not null) return byCode.Id;

        var byId = existing.FirstOrDefault(c => c.Id == trimmed);
        if (byId is not null) return byId.Id;

        if (MobileNormalizer.TryNormalize(trimmed, out var mob))
        {
            var byMobile = existing.FirstOrDefault(c => c.Mobile == mob);
            if (byMobile is not null) return byMobile.Id;
        }

        return null;
    }

    private static string MakeUniqueCode(IReadOnlyList<Customer> existing)
    {
        var used = existing.Select(c => c.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var code = CodeGenerator.NewCode();
            if (used.Add(code)) return code;
        }
        throw new InvalidOperationException("Unable to allocate a unique customer code after 20 attempts.");
    }
}
