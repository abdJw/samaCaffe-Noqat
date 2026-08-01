using SkyLoyalty.Domain;
using SkyLoyalty.Services.Engine;

namespace SkyLoyalty.Tests;

public sealed class PointsEngineTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 1, 12, 0, 0, TimeSpan.FromHours(3));

    [Fact]
    public void First_visit_awards_visit_points_and_no_invoice_when_no_amount()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"));
        var engine = new PointsEngine(ctx);

        var result = engine.Earn(new EarnRequest("C1", null, Now));

        result.BlockedReason.Should().BeNull();
        result.TotalAwarded.Should().Be(10);
        result.Entries.Should().ContainSingle(e => e.Type == EntryType.Visit);
    }

    [Fact]
    public void Visit_plus_invoice_awards_both_with_floor_rounding()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"));
        var engine = new PointsEngine(ctx);

        var result = engine.Earn(new EarnRequest("C1", 12.5m, Now));

        result.BlockedReason.Should().BeNull();
        result.TotalAwarded.Should().Be(10 + 25); // 12.5 * 2 = 25.0, floor -> 25
        result.Entries.Should().Contain(e => e.Type == EntryType.Invoice && e.Points == 25 && e.Invoice == 12.5m);
    }

    [Fact]
    public void Visit_within_cooldown_is_blocked()
    {
        var recent = Now.AddMinutes(-60);
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1", new PointEntry(recent, "C1", EntryType.Visit, 10, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var result = engine.Earn(new EarnRequest("C1", null, Now));

        result.BlockedReason.Should().Be("visit_cooldown");
        result.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Visit_after_cooldown_is_allowed()
    {
        var earlier = Now.AddHours(-4);
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1", new PointEntry(earlier, "C1", EntryType.Visit, 10, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var result = engine.Earn(new EarnRequest("C1", null, Now));

        result.BlockedReason.Should().BeNull();
        result.TotalAwarded.Should().Be(10);
    }

    [Fact]
    public void Daily_cap_blocks_third_visit_same_day()
    {
        var early = new DateTimeOffset(Now.Year, Now.Month, Now.Day, 8, 0, 0, Now.Offset);
        var mid = new DateTimeOffset(Now.Year, Now.Month, Now.Day, 14, 0, 0, Now.Offset);
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1",
                new PointEntry(early, "C1", EntryType.Visit, 10, null, "system", ""),
                new PointEntry(mid, "C1", EntryType.Visit, 10, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var third = new DateTimeOffset(Now.Year, Now.Month, Now.Day, 20, 0, 0, Now.Offset);
        var result = engine.Earn(new EarnRequest("C1", null, third));

        result.BlockedReason.Should().Be("visit_daily_cap");
    }

    [Fact]
    public void Referral_pays_out_only_on_referees_first_visit()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("REF"))
            .WithCustomer(FakePointsContext.Customer("NEW", referredBy: "REF"));
        var engine = new PointsEngine(ctx);

        var first = engine.Earn(new EarnRequest("NEW", null, Now));
        first.Entries.Should().Contain(e => e.Type == EntryType.Referral && e.CustomerId == "REF" && e.Points == 50);
        first.Entries.Should().Contain(e => e.Type == EntryType.Referral && e.CustomerId == "NEW" && e.Points == 25);

        // Simulate the first visit being persisted, then a second visit later.
        foreach (var entry in first.Entries) { ctx.WithEntries(entry.CustomerId, entry); }

        var second = engine.Earn(new EarnRequest("NEW", null, Now.AddHours(4)));
        second.Entries.Should().OnlyContain(e => e.Type != EntryType.Referral);
    }

    [Fact]
    public void Redeem_below_min_is_blocked()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1", new PointEntry(Now, "C1", EntryType.Visit, 500, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var result = engine.Redeem("C1", 50, "cashier1");
        result.BlockedReason.Should().Be("below_min");
    }

    [Fact]
    public void Redeem_over_balance_is_blocked()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1", new PointEntry(Now, "C1", EntryType.Visit, 100, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var result = engine.Redeem("C1", 200, "cashier1");
        result.BlockedReason.Should().Be("insufficient_balance");
    }

    [Fact]
    public void Redeem_emits_negative_entry_and_reduces_balance()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1", new PointEntry(Now, "C1", EntryType.Visit, 500, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var result = engine.Redeem("C1", 200, "cashier1");
        result.BlockedReason.Should().BeNull();
        result.Entries.Should().ContainSingle(e => e.Type == EntryType.Redeem && e.Points == -200);
    }

    [Theory]
    [InlineData(0, Tier.None)]
    [InlineData(400, Tier.None)]
    [InlineData(500, Tier.Silver)]
    [InlineData(1600, Tier.Gold)]
    [InlineData(5000, Tier.Platinum)]
    public void TierFor_returns_expected_tier(int balance, Tier expected)
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules());
        var engine = new PointsEngine(ctx);
        engine.TierFor(balance).Should().Be(expected);
    }

    [Fact]
    public void Adjust_entry_with_negative_points_reverses_a_visit()
    {
        // Manager moderation: reversing a visit is done by appending an Adjust
        // entry with negative points. Balance = sum of all points, so the
        // reversal cancels the visit exactly.
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1",
                new PointEntry(Now, "C1", EntryType.Visit, 10, null, "cashier", ""),
                new PointEntry(Now.AddHours(1), "C1", EntryType.Adjust, -10, null, "manager",
                    "reverse Visit @ 2026-08-01 12:00 — cashier error"));
        var engine = new PointsEngine(ctx);

        engine.Balance("C1").Should().Be(0);
    }

    [Fact]
    public void Expiries_write_negative_entry_for_stale_points_only_once_per_day()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1",
                new PointEntry(Now.AddMonths(-14), "C1", EntryType.Visit, 100, null, "system", ""),
                new PointEntry(Now.AddMonths(-13), "C1", EntryType.Invoice, 50, 25m, "system", ""));
        var engine = new PointsEngine(ctx);

        var first = engine.ComputeExpiries(Now);
        first.Should().ContainSingle();
        first[0].Points.Should().Be(-150);

        // Idempotent per day: pretend the entry was persisted.
        ctx.WithEntries("C1", first[0]);
        var second = engine.ComputeExpiries(Now);
        second.Should().BeEmpty();
    }
}
