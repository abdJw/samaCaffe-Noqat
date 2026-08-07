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
        result.TotalAwarded.Should().Be(20);
        result.Entries.Should().ContainSingle(e => e.Type == EntryType.Visit);
    }

    [Fact]
    public void Invoice_below_threshold_gives_only_visit_points()
    {
        // Threshold is 15.000; anything under it earns just the visit points.
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"));
        var engine = new PointsEngine(ctx);

        var result = engine.Earn(new EarnRequest("C1", 14.999m, Now));

        result.BlockedReason.Should().BeNull();
        result.TotalAwarded.Should().Be(20);
        result.Entries.Should().OnlyContain(e => e.Type == EntryType.Visit);
    }

    [Fact]
    public void Invoice_at_or_above_threshold_gives_visit_plus_flat_bonus()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"));
        var engine = new PointsEngine(ctx);

        var result = engine.Earn(new EarnRequest("C1", 15.000m, Now));

        result.BlockedReason.Should().BeNull();
        result.TotalAwarded.Should().Be(20 + 100);
        result.Entries.Should().Contain(e => e.Type == EntryType.Invoice && e.Points == 100 && e.Invoice == 15.000m);
    }

    [Fact]
    public void Visit_within_cooldown_is_blocked()
    {
        var recent = Now.AddMinutes(-60);
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1", new PointEntry(recent, "C1", EntryType.Visit, 20, null, "system", ""));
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
            .WithEntries("C1", new PointEntry(earlier, "C1", EntryType.Visit, 20, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var result = engine.Earn(new EarnRequest("C1", null, Now));

        result.BlockedReason.Should().BeNull();
        result.TotalAwarded.Should().Be(20);
    }

    [Fact]
    public void Daily_cap_blocks_third_visit_same_day()
    {
        var early = new DateTimeOffset(Now.Year, Now.Month, Now.Day, 8, 0, 0, Now.Offset);
        var mid = new DateTimeOffset(Now.Year, Now.Month, Now.Day, 14, 0, 0, Now.Offset);
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1",
                new PointEntry(early, "C1", EntryType.Visit, 20, null, "system", ""),
                new PointEntry(mid, "C1", EntryType.Visit, 20, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var third = new DateTimeOffset(Now.Year, Now.Month, Now.Day, 20, 0, 0, Now.Offset);
        var result = engine.Earn(new EarnRequest("C1", null, third));

        result.BlockedReason.Should().Be("visit_daily_cap");
    }

    [Fact]
    public void Referred_customers_first_visit_does_not_auto_award()
    {
        // The engine no longer auto-awards on ReferredBy. Invitation bonuses are
        // driven by the manual checkbox in RecordVisitViewModel.
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("REF"))
            .WithCustomer(FakePointsContext.Customer("NEW", referredBy: "REF"));
        var engine = new PointsEngine(ctx);

        var first = engine.Earn(new EarnRequest("NEW", null, Now));

        first.BlockedReason.Should().BeNull();
        first.Entries.Should().OnlyContain(e => e.Type != EntryType.Referral);
    }

    [Fact]
    public void Redeem_below_min_is_blocked()
    {
        // Default minimum is now 1000.
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1", new PointEntry(Now, "C1", EntryType.Visit, 1500, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var result = engine.Redeem("C1", 999, "cashier1");
        result.BlockedReason.Should().Be("below_min");
    }

    [Fact]
    public void Redeem_over_balance_is_blocked()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1", new PointEntry(Now, "C1", EntryType.Visit, 1200, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var result = engine.Redeem("C1", 2000, "cashier1");
        result.BlockedReason.Should().Be("insufficient_balance");
    }

    [Fact]
    public void Redeem_emits_negative_entry_and_reduces_balance()
    {
        var ctx = new FakePointsContext(FakePointsContext.DefaultRules())
            .WithCustomer(FakePointsContext.Customer("C1"))
            .WithEntries("C1", new PointEntry(Now, "C1", EntryType.Visit, 2000, null, "system", ""));
        var engine = new PointsEngine(ctx);

        var result = engine.Redeem("C1", 1000, "cashier1");
        result.BlockedReason.Should().BeNull();
        result.Entries.Should().ContainSingle(e => e.Type == EntryType.Redeem && e.Points == -1000);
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
                new PointEntry(Now, "C1", EntryType.Visit, 20, null, "cashier", ""),
                new PointEntry(Now.AddHours(1), "C1", EntryType.Adjust, -20, null, "manager",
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
