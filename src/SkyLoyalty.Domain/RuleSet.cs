using System.Collections.Generic;

namespace SkyLoyalty.Domain;

public sealed record VisitRule(int Points, int CooldownMinutes, int MaxPerDay);

public sealed record InvoiceRule(int PointsPerDinar, string Rounding, decimal MinInvoice);

public sealed record ReferralRule(int ReferrerPoints, int RefereePoints, string AwardOn);

public sealed record RedeemRule(int PointsPerDinar, int MinRedeem);

public sealed record ExpiryRule(int Months, int WarnDaysBefore);

public sealed record RuleSet(
    VisitRule Visit,
    InvoiceRule Invoice,
    ReferralRule Referral,
    RedeemRule Redeem,
    IReadOnlyDictionary<string, int> Tiers,
    ExpiryRule Expiry);
