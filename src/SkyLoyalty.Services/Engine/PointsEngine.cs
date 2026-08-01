using SkyLoyalty.Domain;

namespace SkyLoyalty.Services.Engine;

/// <summary>
/// Pure engine per PLAN.md §Appendix B. All I/O is behind <see cref="IPointsContext"/>.
/// Returns entries to append, does not persist them.
/// </summary>
public sealed class PointsEngine : IPointsEngine
{
    private readonly IPointsContext _ctx;
    private readonly TimeProvider _clock;

    public PointsEngine(IPointsContext ctx) : this(ctx, TimeProvider.System) { }

    public PointsEngine(IPointsContext ctx, TimeProvider clock)
    {
        _ctx = ctx;
        _clock = clock;
    }

    public int Balance(string customerId)
        => _ctx.LedgerFor(customerId).Sum(e => e.Points);

    public EarnResult Earn(EarnRequest request)
    {
        var rules = _ctx.Rules;
        var customer = _ctx.FindCustomer(request.CustomerId);
        if (customer is null)
        {
            return new EarnResult(Array.Empty<PointEntry>(), 0, "customer_not_found");
        }

        var pastEntries = _ctx.LedgerFor(request.CustomerId);
        var pastVisits = pastEntries.Where(e => e.Type == EntryType.Visit).ToList();

        // §6 — visit cooldown.
        var lastVisit = pastVisits.OrderByDescending(e => e.Ts).FirstOrDefault();
        if (lastVisit is not null)
        {
            var elapsed = request.At - lastVisit.Ts;
            if (elapsed.TotalMinutes < rules.Visit.CooldownMinutes)
            {
                return new EarnResult(Array.Empty<PointEntry>(), 0, "visit_cooldown");
            }
        }

        // §6 — daily cap on visits.
        var visitsToday = pastVisits.Count(e => e.Ts.Date == request.At.Date);
        if (visitsToday >= rules.Visit.MaxPerDay)
        {
            return new EarnResult(Array.Empty<PointEntry>(), 0, "visit_daily_cap");
        }

        var isFirstVisit = pastVisits.Count == 0;
        var entries = new List<PointEntry>
        {
            new(request.At, customer.Id, EntryType.Visit, rules.Visit.Points, null, "system", string.Empty)
        };

        if (request.InvoiceAmount is decimal amount && amount >= rules.Invoice.MinInvoice)
        {
            var raw = amount * rules.Invoice.PointsPerDinar;
            var invoicePts = rules.Invoice.Rounding switch
            {
                "ceiling" => (int)Math.Ceiling(raw),
                "round" => (int)Math.Round(raw, MidpointRounding.AwayFromZero),
                _ => (int)Math.Floor(raw) // "floor" default
            };

            if (invoicePts > 0)
            {
                entries.Add(new PointEntry(
                    request.At, customer.Id, EntryType.Invoice, invoicePts, amount, "system", string.Empty));
            }
        }

        // §6 — referral pays on referee's first actual visit, not at signup.
        if (isFirstVisit
            && customer.ReferredBy is string referrer
            && !string.IsNullOrWhiteSpace(referrer)
            && _ctx.FindCustomer(referrer) is not null)
        {
            entries.Add(new PointEntry(
                request.At, referrer, EntryType.Referral,
                rules.Referral.ReferrerPoints, null, "system", customer.Id));
            entries.Add(new PointEntry(
                request.At, customer.Id, EntryType.Referral,
                rules.Referral.RefereePoints, null, "system", referrer));
        }

        var total = entries.Sum(e => e.Points);
        return new EarnResult(entries, total, null);
    }

    public EarnResult Redeem(string customerId, int points, string operatorId)
    {
        var rules = _ctx.Rules;
        if (points <= 0)
        {
            return new EarnResult(Array.Empty<PointEntry>(), 0, "invalid_amount");
        }

        if (points < rules.Redeem.MinRedeem)
        {
            return new EarnResult(Array.Empty<PointEntry>(), 0, "below_min");
        }

        var balance = Balance(customerId);
        if (points > balance)
        {
            return new EarnResult(Array.Empty<PointEntry>(), 0, "insufficient_balance");
        }

        var dinars = (decimal)points / rules.Redeem.PointsPerDinar;
        var note = $"redeem {points} pts ≈ {dinars:F3} JOD";
        var entry = new PointEntry(
            _clock.GetLocalNow(), customerId, EntryType.Redeem, -points, null, operatorId, note);
        return new EarnResult(new[] { entry }, -points, null);
    }

    /// <summary>
    /// Computes tier from a balance using the rules' thresholds.
    /// </summary>
    public Tier TierFor(int balance)
    {
        var tiers = _ctx.Rules.Tiers;
        if (tiers.TryGetValue("platinum", out var p) && balance >= p) return Tier.Platinum;
        if (tiers.TryGetValue("gold", out var g) && balance >= g) return Tier.Gold;
        if (tiers.TryGetValue("silver", out var s) && balance >= s) return Tier.Silver;
        return Tier.None;
    }

    /// <summary>
    /// Startup task — expires points earned before the cutoff that are still
    /// on-balance (i.e., not offset by redemptions or earlier expiries).
    /// Runs at most once per day per customer.
    /// </summary>
    public IReadOnlyList<PointEntry> ComputeExpiries(DateTimeOffset now)
    {
        var rules = _ctx.Rules;
        var cutoff = now.AddMonths(-rules.Expiry.Months);
        var results = new List<PointEntry>();

        foreach (var customer in _ctx.AllCustomers())
        {
            if (!customer.Active) continue;

            var entries = _ctx.LedgerFor(customer.Id);
            if (entries.Count == 0) continue;

            var alreadyExpiredToday = entries.Any(e =>
                e.Type == EntryType.Expire && e.Ts.Date == now.Date);
            if (alreadyExpiredToday) continue;

            var earnedBeforeCutoff = entries
                .Where(e => e.Ts < cutoff && e.Points > 0)
                .Sum(e => e.Points);

            var already = entries
                .Where(e => e.Type is EntryType.Redeem or EntryType.Expire)
                .Sum(e => -e.Points); // Redeem/Expire points are stored negative.

            var expirable = earnedBeforeCutoff - already;
            if (expirable <= 0) continue;

            results.Add(new PointEntry(
                now, customer.Id, EntryType.Expire, -expirable, null, "system",
                $"expired {expirable} pts earned before {cutoff:yyyy-MM-dd}"));
        }

        return results;
    }
}
