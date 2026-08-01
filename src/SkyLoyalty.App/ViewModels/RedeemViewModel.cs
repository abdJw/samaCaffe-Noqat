using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.Data;
using SkyLoyalty.Domain;
using SkyLoyalty.Services;
using SkyLoyalty.Services.Auth;
using SkyLoyalty.Services.Customers;

namespace SkyLoyalty.App.ViewModels;

public sealed partial class RedeemViewModel : ObservableObject
{
    private readonly ICustomerService _customers;
    private readonly PointsEngineFactory _engineFactory;
    private readonly IJsonStore _store;
    private readonly Settings _settings;
    private readonly IAuthService _auth;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _nav;
    private readonly SessionContext _session;

    public RedeemViewModel(
        ICustomerService customers,
        PointsEngineFactory engineFactory,
        IJsonStore store,
        Settings settings,
        IAuthService auth,
        IDialogService dialogs,
        INavigationService nav,
        SessionContext session)
    {
        _customers = customers;
        _engineFactory = engineFactory;
        _store = store;
        _settings = settings;
        _auth = auth;
        _dialogs = dialogs;
        _nav = nav;
        _session = session;
    }

    [ObservableProperty] private Customer? _customer;
    [ObservableProperty] private int _balance;
    [ObservableProperty] private string _points = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    private decimal _dinarValue;

    public string PreviewText => $"القيمة: {DinarValue:F3} د.أ.";

    public void Load(string customerId)
    {
        Customer = _customers.FindById(customerId);
        var engine = _engineFactory.Create();
        Balance = engine.Balance(customerId);
        Points = string.Empty;
    }

    partial void OnPointsChanged(string value) => Recompute();

    private void Recompute()
    {
        if (int.TryParse(Points, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pts))
        {
            var rate = _engineFactory.Create();
            var per = rate is null ? 20 : _store.LoadRules().Redeem.PointsPerDinar;
            DinarValue = per == 0 ? 0 : (decimal)pts / per;
        }
        else
        {
            DinarValue = 0;
        }
    }

    [RelayCommand]
    private void Confirm()
    {
        if (Customer is null) return;
        if (!int.TryParse(Points, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pts))
        {
            _dialogs.Error("خطأ", "الرجاء إدخال عدد صحيح للنقاط.");
            return;
        }

        var threshold = _settings.Redemption?.ManagerPinThreshold ?? 200;
        if (pts >= threshold && !_session.IsManager)
        {
            var pin = _dialogs.PromptPin("رمز المدير مطلوب");
            if (pin is null) return;
            if (_auth.Authenticate(pin) != Role.Manager)
            {
                _dialogs.Error("خطأ", "رمز غير صحيح.");
                return;
            }
        }

        var engine = _engineFactory.Create();
        var result = engine.Redeem(Customer.Id, pts, _session.OperatorId);
        if (result.BlockedReason is string reason)
        {
            _dialogs.Error("رفض", ReasonMessage(reason));
            return;
        }

        foreach (var e in result.Entries)
        {
            _store.AppendLedger(e);
        }

        Log.Information("Redeemed {Points} pts for {CustomerId}", pts, Customer.Id);
        _nav.ShowCustomerProfile(Customer.Id);
    }

    [RelayCommand]
    private void Cancel()
    {
        if (Customer is not null) _nav.ShowCustomerProfile(Customer.Id);
        else _nav.Show<CustomersListViewModel>();
    }

    private static string ReasonMessage(string reason) => reason switch
    {
        "invalid_amount" => "الرجاء إدخال عدد أكبر من صفر.",
        "below_min" => "أقل مما هو مسموح.",
        "insufficient_balance" => "الرصيد غير كافٍ.",
        _ => reason
    };
}
