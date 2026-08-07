using System.Collections.Generic;

namespace SkyLoyalty.Domain;

public sealed record WelcomeRule(int Points);

public sealed record VisitRule(int Points, int CooldownMinutes, int MaxPerDay);

public sealed record InvoiceRule(decimal ThresholdAmount, int BonusPoints);

public sealed record ReferralRule(int Points);

public sealed record RedeemRule(int PointsPerDinar, int MinRedeem);

public sealed record ExpiryRule(int Months, int WarnDaysBefore);

public sealed record RuleSet(
    WelcomeRule Welcome,
    VisitRule Visit,
    InvoiceRule Invoice,
    ReferralRule Referral,
    RedeemRule Redeem,
    IReadOnlyDictionary<string, int> Tiers,
    ExpiryRule Expiry);
