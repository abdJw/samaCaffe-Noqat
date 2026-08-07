using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.Data;
using SkyLoyalty.Domain;
using SkyLoyalty.Services.Customers;

namespace SkyLoyalty.App.ViewModels;

public sealed partial class RecordVisitViewModel : ObservableObject
{
    private readonly ICustomerService _customers;
    private readonly PointsEngineFactory _engineFactory;
    private readonly IJsonStore _store;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _nav;
    private readonly SessionContext _session;

    public RecordVisitViewModel(
        ICustomerService customers,
        PointsEngineFactory engineFactory,
        IJsonStore store,
        IDialogService dialogs,
        INavigationService nav,
        SessionContext session)
    {
        _customers = customers;
        _engineFactory = engineFactory;
        _store = store;
        _dialogs = dialogs;
        _nav = nav;
        _session = session;
    }

    [ObservableProperty] private Customer? _customer;
    [ObservableProperty] private string _invoiceAmount = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    private int _previewPoints;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    private int _previewFriendBonus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    private bool _friendCapReached;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    private bool _bringingFriend;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    private string? _blockedReason;

    public string PreviewText
    {
        get
        {
            if (BlockedReason is not null)
            {
                return BlockedReasonMessage(BlockedReason);
            }

            var total = PreviewPoints + PreviewFriendBonus;
            var line = $"سيتم إضافة {total} نقطة";
            if (BringingFriend && FriendCapReached)
            {
                line += "\nبلغ العميل الحد الأقصى للتوصيات — لن تُضاف نقاط توصية.";
            }
            else if (PreviewFriendBonus > 0)
            {
                line += $"\nمنها {PreviewFriendBonus} نقطة توصية على إضافة صديق.";
            }
            return line;
        }
    }

    public void Load(string customerId)
    {
        Customer = _customers.FindById(customerId);
        InvoiceAmount = string.Empty;
        BringingFriend = false;
        Recompute();
    }

    partial void OnInvoiceAmountChanged(string value) => Recompute();
    partial void OnBringingFriendChanged(bool value) => Recompute();

    private void Recompute()
    {
        if (Customer is null)
        {
            PreviewPoints = 0;
            PreviewFriendBonus = 0;
            FriendCapReached = false;
            BlockedReason = null;
            return;
        }

        decimal? invoice = ParseInvoice(InvoiceAmount);

        var engine = _engineFactory.Create();
        var result = engine.Earn(new EarnRequest(Customer.Id, invoice, DateTimeOffset.Now));
        PreviewPoints = result.TotalAwarded;
        BlockedReason = result.BlockedReason;

        var rules = _store.LoadRules();
        var referralsSoFar = CountReferralBonuses(Customer.Id);
        FriendCapReached = referralsSoFar >= rules.Referral.LifetimeCap;
        PreviewFriendBonus = BringingFriend && !FriendCapReached && BlockedReason is null
            ? rules.Referral.ReferrerPoints
            : 0;
    }

    [RelayCommand]
    private void Confirm()
    {
        if (Customer is null) return;
        Recompute();

        if (BlockedReason is not null)
        {
            _dialogs.Error("لا يمكن التسجيل", BlockedReasonMessage(BlockedReason));
            return;
        }

        var now = DateTimeOffset.Now;
        var invoice = ParseInvoice(InvoiceAmount);

        var engine = _engineFactory.Create();
        var result = engine.Earn(new EarnRequest(Customer.Id, invoice, now));

        foreach (var entry in result.Entries)
        {
            _store.AppendLedger(entry);
        }

        var rules = _store.LoadRules();
        if (BringingFriend)
        {
            var referralsSoFar = CountReferralBonuses(Customer.Id);
            if (referralsSoFar >= rules.Referral.LifetimeCap)
            {
                _dialogs.Info(
                    "الحد الأقصى",
                    "بلغ العميل الحد الأقصى للتوصيات. تم تسجيل الزيارة دون إضافة نقاط توصية.");
            }
            else
            {
                // Same Ts as the visit so the customer-profile group renders them together.
                var friendBonus = new PointEntry(
                    now, Customer.Id, EntryType.Referral,
                    rules.Referral.ReferrerPoints, null,
                    _session.OperatorId, "manual referral bonus");
                _store.AppendLedger(friendBonus);
                Log.Information(
                    "Manual referral bonus of {Points} pts for {CustomerId} by {User}",
                    rules.Referral.ReferrerPoints, Customer.Id, _session.OperatorId);
            }
        }

        Log.Information("Recorded visit for {CustomerId}: {Points} pts", Customer.Id, result.TotalAwarded);
        _nav.ShowCustomerProfile(Customer.Id);
    }

    [RelayCommand]
    private void Cancel()
    {
        if (Customer is not null)
        {
            _nav.ShowCustomerProfile(Customer.Id);
        }
        else
        {
            _nav.Show<CustomersListViewModel>();
        }
    }

    private int CountReferralBonuses(string customerId)
    {
        // Count every referral credit this customer has received on either side.
        // The auto path fires at most once per customer (isFirstVisit guard),
        // so this naturally caps total referral-earning events.
        var count = 0;
        var now = DateTimeOffset.Now;
        for (var i = 0; i < 24; i++)
        {
            var when = now.AddMonths(-i);
            foreach (var e in _store.ReadLedgerMonth(when.Year, when.Month))
            {
                if (e.CustomerId == customerId && e.Type == EntryType.Referral && e.Points > 0)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static decimal? ParseInvoice(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out parsed))
        {
            return parsed;
        }
        return null;
    }

    private static string BlockedReasonMessage(string reason) => reason switch
    {
        "visit_cooldown" => "الزيارة السابقة قريبة جداً — الرجاء المحاولة لاحقاً.",
        "visit_daily_cap" => "تم تجاوز الحد اليومي للزيارات.",
        "customer_not_found" => "العميل غير موجود.",
        _ => reason
    };
}
