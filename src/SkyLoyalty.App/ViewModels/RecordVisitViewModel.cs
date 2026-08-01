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

    public RecordVisitViewModel(
        ICustomerService customers,
        PointsEngineFactory engineFactory,
        IJsonStore store,
        IDialogService dialogs,
        INavigationService nav)
    {
        _customers = customers;
        _engineFactory = engineFactory;
        _store = store;
        _dialogs = dialogs;
        _nav = nav;
    }

    [ObservableProperty] private Customer? _customer;
    [ObservableProperty] private string _invoiceAmount = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    private int _previewPoints;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    private string? _blockedReason;

    public string PreviewText => BlockedReason is null
        ? $"سيتم إضافة {PreviewPoints} نقطة"
        : BlockedReasonMessage(BlockedReason);

    public void Load(string customerId)
    {
        Customer = _customers.FindById(customerId);
        InvoiceAmount = string.Empty;
        Recompute();
    }

    partial void OnInvoiceAmountChanged(string value) => Recompute();

    private void Recompute()
    {
        if (Customer is null)
        {
            PreviewPoints = 0;
            BlockedReason = null;
            return;
        }

        decimal? invoice = null;
        if (!string.IsNullOrWhiteSpace(InvoiceAmount))
        {
            if (decimal.TryParse(InvoiceAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
            {
                invoice = parsed;
            }
            else if (decimal.TryParse(InvoiceAmount, NumberStyles.Number, CultureInfo.CurrentCulture, out parsed))
            {
                invoice = parsed;
            }
        }

        var engine = _engineFactory.Create();
        var result = engine.Earn(new EarnRequest(Customer.Id, invoice, DateTimeOffset.Now));
        PreviewPoints = result.TotalAwarded;
        BlockedReason = result.BlockedReason;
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

        decimal? invoice = null;
        if (!string.IsNullOrWhiteSpace(InvoiceAmount)
            && decimal.TryParse(InvoiceAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amt))
        {
            invoice = amt;
        }

        var engine = _engineFactory.Create();
        var result = engine.Earn(new EarnRequest(Customer.Id, invoice, DateTimeOffset.Now));

        foreach (var entry in result.Entries)
        {
            _store.AppendLedger(entry);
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

    private static string BlockedReasonMessage(string reason) => reason switch
    {
        "visit_cooldown" => "الزيارة السابقة قريبة جداً — الرجاء المحاولة لاحقاً.",
        "visit_daily_cap" => "تم تجاوز الحد اليومي للزيارات.",
        "customer_not_found" => "العميل غير موجود.",
        _ => reason
    };
}
