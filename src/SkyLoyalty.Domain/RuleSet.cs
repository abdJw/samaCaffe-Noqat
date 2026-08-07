using System.Collections.Generic;

namespace SkyLoyalty.Domain;

public sealed record VisitRule(int Points, int CooldownMinutes, int MaxPerDay);

public sealed record InvoiceRule(int PointsPerDinar, string Rounding, decimal MinInvoice);

public sealed record ReferralRule
{
    public int ReferrerPoints { get; init; }
    public int RefereePoints { get; init; }
    public string AwardOn { get; init; } = "firstVisit";

    // Missing in older rules.json — deserializer keeps the default rather than zeroing it.
    public int LifetimeCap { get; init; } = 10;

    public ReferralRule() { }

    public ReferralRule(int referrerPoints, int refereePoints, string awardOn, int lifetimeCap = 10)
    {
        ReferrerPoints = referrerPoints;
        RefereePoints = refereePoints;
        AwardOn = awardOn;
        LifetimeCap = lifetimeCap;
    }
}

public sealed record RedeemRule(int PointsPerDinar, int MinRedeem);

public sealed record ExpiryRule(int Months, int WarnDaysBefore);

public sealed record RuleSet(
    VisitRule Visit,
    InvoiceRule Invoice,
    ReferralRule Referral,
    RedeemRule Redeem,
    IReadOnlyDictionary<string, int> Tiers,
    ExpiryRule Expiry);
