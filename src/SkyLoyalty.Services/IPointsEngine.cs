using SkyLoyalty.Domain;

namespace SkyLoyalty.Services;

/// <summary>
/// Pure points engine per PLAN.md §Appendix B. No I/O — takes rules + ledger,
/// returns entries to append. Reusable server-side in Phase 2 (§11).
/// </summary>
public interface IPointsEngine
{
    int Balance(string customerId);
    EarnResult Earn(EarnRequest request);
    EarnResult Redeem(string customerId, int points, string operatorId);
}
