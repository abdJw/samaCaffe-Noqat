using SkyLoyalty.Data;
using SkyLoyalty.Services.Customers;

namespace SkyLoyalty.Tests;

public sealed class CustomerServiceTests : IDisposable
{
    private readonly string _root;
    private readonly JsonStore _store;
    private readonly CustomerService _service;

    public CustomerServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sky-cust-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _store = new JsonStore(_root);
        _store.EnsureLayout();

        // Seed a rules file so LoadRules works if the service ever needs it.
        var rules = @"{""visit"":{""points"":10,""cooldownMinutes"":180,""maxPerDay"":2},""invoice"":{""pointsPerDinar"":2,""rounding"":""floor"",""minInvoice"":1.0},""referral"":{""referrerPoints"":50,""refereePoints"":25,""awardOn"":""firstVisit""},""redeem"":{""pointsPerDinar"":20,""minRedeem"":100},""tiers"":{""silver"":500,""gold"":1500,""platinum"":4000},""expiry"":{""months"":12,""warnDaysBefore"":30}}";
        File.WriteAllText(Path.Combine(_root, "config", "rules.json"), rules);

        _service = new CustomerService(_store);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void Register_assigns_id_and_code_and_persists()
    {
        var c = _service.Register("أحمد الخطيب", "0791234567");

        c.Id.Should().Be("C000001");
        c.Code.Should().StartWith("SKY-");
        c.Mobile.Should().Be("+962791234567");
        c.Active.Should().BeTrue();

        // Persisted?
        _service.FindById("C000001").Should().NotBeNull();
    }

    [Fact]
    public void Register_duplicate_mobile_throws()
    {
        _service.Register("Ahmed", "0791234567");
        Action act = () => _service.Register("Someone Else", "+962791234567");
        act.Should().Throw<DuplicateMobileException>();
    }

    [Fact]
    public void FindByMobile_normalises_input()
    {
        _service.Register("Ahmed", "0791234567");
        _service.FindByMobile("962791234567").Should().NotBeNull();
        _service.FindByMobile("00962791234567").Should().NotBeNull();
    }

    [Fact]
    public void Search_matches_by_arabic_name_normalised()
    {
        _service.Register("أحمد الخطيب", "0791111111");
        var results = _service.Search("احمد");
        results.Should().ContainSingle();
    }

    [Fact]
    public void Search_matches_by_code()
    {
        var c = _service.Register("Sara", "0792222222");
        _service.Search(c.Code).Should().ContainSingle(x => x.Id == c.Id);
    }

    [Fact]
    public void Referrer_hint_resolved_from_code()
    {
        var referrer = _service.Register("Ali", "0793333333");
        var referee = _service.Register("Mona", "0794444444", referrer.Code);
        referee.ReferredBy.Should().Be(referrer.Id);
    }

    [Fact]
    public void Deactivate_hides_customer_from_active_searches()
    {
        var c = _service.Register("Sara", "0795555555");
        _service.Deactivate(c.Id);
        _service.FindByMobile("0795555555").Should().BeNull();
    }

    [Fact]
    public void HardDelete_removes_customer_and_wipes_their_ledger_entries()
    {
        var target = _service.Register("Ali", "0796666666");
        var other = _service.Register("Layla", "0797777777");

        var baseTs = new DateTimeOffset(DateTime.Today.AddHours(9), TimeSpan.FromHours(3));
        _store.AppendLedger(new SkyLoyalty.Domain.PointEntry(baseTs,               target.Id, SkyLoyalty.Domain.EntryType.Visit,   10, null,  "cashier", ""));
        _store.AppendLedger(new SkyLoyalty.Domain.PointEntry(baseTs.AddMinutes(5), other.Id,  SkyLoyalty.Domain.EntryType.Visit,   10, null,  "cashier", ""));
        _store.AppendLedger(new SkyLoyalty.Domain.PointEntry(baseTs.AddMinutes(10),target.Id, SkyLoyalty.Domain.EntryType.Invoice, 24, 12.5m, "cashier", ""));

        var removed = _service.HardDelete(target.Id);

        removed.Should().Be(2);
        _service.FindById(target.Id).Should().BeNull();
        _service.FindById(other.Id).Should().NotBeNull();

        var remaining = _store.ReadLedgerMonth(baseTs.Year, baseTs.Month);
        remaining.Should().OnlyContain(e => e.CustomerId == other.Id);
    }

    [Fact]
    public void HardDelete_of_unknown_id_returns_zero_and_leaves_state_untouched()
    {
        var kept = _service.Register("Zaid", "0798888888");
        _service.HardDelete("C999999").Should().Be(0);
        _service.FindById(kept.Id).Should().NotBeNull();
    }
}
