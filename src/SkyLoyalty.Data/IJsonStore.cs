using SkyLoyalty.Domain;

namespace SkyLoyalty.Data;

public interface IJsonStore
{
    string DataRoot { get; }

    IReadOnlyList<Customer> LoadCustomers();
    void SaveCustomers(IReadOnlyList<Customer> customers);

    void AppendLedger(PointEntry entry);
    IReadOnlyList<PointEntry> ReadLedgerMonth(int year, int month);

    RuleSet LoadRules();

    /// <summary>
    /// Atomic write of <c>config/rules.json</c> using the same tmp → Replace
    /// pattern as <see cref="SaveCustomers"/>. Leaves a <c>.backup</c> on disk.
    /// </summary>
    void SaveRules(RuleSet rules);

    Settings LoadSettings();

    /// <summary>
    /// Removes every ledger line for <paramref name="customerId"/> from the
    /// last 24 monthly files. Each affected file is atomically rewritten
    /// (tmp → File.Replace → .backup). Returns the total number of lines
    /// removed across all months. Does not touch the customer master —
    /// callers run <see cref="SaveCustomers"/> for that.
    /// </summary>
    int DeleteCustomerAndEntries(string customerId);

    /// <summary>
    /// Creates the folder tree under <see cref="DataRoot"/> on first run.
    /// </summary>
    void EnsureLayout();
}
