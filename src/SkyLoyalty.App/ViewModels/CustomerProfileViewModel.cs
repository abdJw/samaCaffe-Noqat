using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.App.Services;
using SkyLoyalty.Data;
using SkyLoyalty.Domain;
using SkyLoyalty.Services;
using SkyLoyalty.Services.Customers;

namespace SkyLoyalty.App.ViewModels;

/// <summary>
/// UI-only projection of a set of ledger entries that logically belong together
/// (a single visit produces 1–3 entries with the same <c>Ts</c>). Redeem/Expire/
/// Adjust operations become singleton groups.
/// </summary>
public sealed record HistoryGroup(
    DateTimeOffset Ts,
    string Header,
    int Total,
    IReadOnlyList<PointEntry> Entries);

public sealed partial class CustomerProfileViewModel : ObservableObject
{
    private readonly ICustomerService _customers;
    private readonly PointsEngineFactory _engineFactory;
    private readonly IQrService _qr;
    private readonly IWhatsAppService _wa;
    private readonly IJsonStore _store;
    private readonly Settings _settings;
    private readonly INavigationService _nav;
    private readonly IDialogService _dialogs;
    private readonly LogoProvider _logo;
    private readonly SessionContext _session;

    public CustomerProfileViewModel(
        ICustomerService customers,
        PointsEngineFactory engineFactory,
        IQrService qr,
        IWhatsAppService wa,
        IJsonStore store,
        Settings settings,
        INavigationService nav,
        IDialogService dialogs,
        LogoProvider logo,
        SessionContext session)
    {
        _customers = customers;
        _engineFactory = engineFactory;
        _qr = qr;
        _wa = wa;
        _store = store;
        _settings = settings;
        _nav = nav;
        _dialogs = dialogs;
        _logo = logo;
        _session = session;
    }

    public SessionContext Session => _session;

    [ObservableProperty] private Customer? _customer;
    [ObservableProperty] private int _balance;
    [ObservableProperty] private Tier _tier;
    [ObservableProperty] private BitmapImage? _qrImage;

    public ObservableCollection<HistoryGroup> History { get; } = new();

    public void Load(string customerId)
    {
        var customer = _customers.FindById(customerId);
        if (customer is null)
        {
            _dialogs.Error("خطأ", "العميل غير موجود.");
            _nav.Show<CustomersListViewModel>();
            return;
        }

        Customer = customer;
        var engine = _engineFactory.Create();
        Balance = engine.Balance(customerId);
        Tier = engine.TierFor(Balance);

        History.Clear();
        var raw = new List<PointEntry>();
        var now = DateTimeOffset.Now;
        for (var i = 0; i < 12; i++)
        {
            var when = now.AddMonths(-i);
            foreach (var e in _store.ReadLedgerMonth(when.Year, when.Month))
            {
                if (e.CustomerId == customerId)
                {
                    raw.Add(e);
                }
            }
        }

        foreach (var group in GroupHistory(raw))
        {
            History.Add(group);
        }

        // If the customer's persisted tier drifted, refresh it.
        if (customer.Tier != Tier)
        {
            _customers.Update(customer with { Tier = Tier });
        }

        LoadQrImage(customer);
    }

    private void LoadQrImage(Customer customer)
    {
        var qrPath = Path.Combine(_store.DataRoot, "qr", customer.Id + ".png");
        byte[] bytes;
        if (File.Exists(qrPath))
        {
            bytes = File.ReadAllBytes(qrPath);
        }
        else
        {
            var payload = _qr.EncodePayload(customer.Code, _settings.ShopWaNumber);
            bytes = _qr.GenerateBrandedPng(payload, _logo.LoadPng());
            Directory.CreateDirectory(Path.GetDirectoryName(qrPath)!);
            File.WriteAllBytes(qrPath, bytes);
        }

        var bmp = new BitmapImage();
        using var ms = new MemoryStream(bytes);
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        QrImage = bmp;
    }

    [RelayCommand]
    private void RecordVisit()
    {
        if (Customer is null) return;
        _nav.ShowRecordVisit(Customer.Id);
    }

    [RelayCommand]
    private void Redeem()
    {
        if (Customer is null) return;
        _nav.ShowRedeem(Customer.Id);
    }

    [RelayCommand]
    private void ResendWhatsApp()
    {
        if (Customer is null) return;
        var qrPath = Path.Combine(_store.DataRoot, "qr", Customer.Id + ".png");
        if (!File.Exists(qrPath))
        {
            _dialogs.Error("خطأ", "لم يتم العثور على صورة الباركود.");
            return;
        }

        try
        {
            _wa.SendWelcome(Customer, File.ReadAllBytes(qrPath), qrPath);
            _dialogs.Info(
                "الباركود جاهز",
                "تم فتح واتساب ونسخ الباركود.\n" +
                "اضغط Enter لإرسال الرسالة، ثم Ctrl+V و Enter لإرسال صورة الباركود.");
        }
        catch (Exception ex)
        {
            _dialogs.Error("فشل واتساب", ex.Message);
        }
    }

    [RelayCommand]
    private void ReverseEntry(PointEntry? entry)
    {
        if (Customer is null || entry is null) return;
        if (!_session.IsManager)
        {
            _dialogs.Error("رفض", "هذه العملية تتطلب دخول المدير.");
            return;
        }
        if (entry.Type == EntryType.Expire)
        {
            _dialogs.Error("غير مسموح", "لا يمكن عكس قيود انتهاء الصلاحية (نظامية).");
            return;
        }

        var newBalance = Balance - entry.Points;
        if (newBalance < 0)
        {
            _dialogs.Error(
                "رصيد سالب",
                $"عكس هذا القيد سيجعل الرصيد {newBalance}. لا يُسمح بذلك.");
            return;
        }

        var confirm = _dialogs.Confirm(
            "تأكيد عكس القيد",
            $"سيتم إضافة قيد تصحيحي ينقص {entry.Points} نقطة.\nهل أنت متأكد؟");
        if (!confirm) return;

        var reason = _dialogs.PromptText("سبب العكس (اختياري)", "أدخل سبب عكس القيد");
        var reasonText = string.IsNullOrWhiteSpace(reason) ? "no reason given" : reason!.Trim();

        var adjust = new PointEntry(
            Ts: DateTimeOffset.Now,
            CustomerId: Customer.Id,
            Type: EntryType.Adjust,
            Points: -entry.Points,
            Invoice: null,
            Operator: _session.OperatorId,
            Note: $"reverse {entry.Type} @ {entry.Ts:yyyy-MM-dd HH:mm} — {reasonText}");

        _store.AppendLedger(adjust);
        Log.Information(
            "Manager {User} reversed {Type} of {Points} pts for {CustomerId}",
            _session.LoggedInUsername, entry.Type, entry.Points, Customer.Id);

        _dialogs.Info("تم", "تم تسجيل قيد العكس.");
        Load(Customer.Id);
    }

    [RelayCommand]
    private void DeleteCustomer()
    {
        if (Customer is null) return;
        if (!_session.IsManager)
        {
            _dialogs.Error("رفض", "هذه العملية تتطلب دخول المدير.");
            return;
        }

        var typed = _dialogs.PromptText(
            "حذف نهائي",
            $"لتأكيد الحذف النهائي، أدخل رقم الجوال:\n{Customer.Mobile}");
        if (string.IsNullOrWhiteSpace(typed)) return;

        if (typed.Trim() != Customer.Mobile)
        {
            _dialogs.Error("لم يتطابق", "الرقم الذي أدخلته لا يطابق رقم العميل.");
            return;
        }

        try
        {
            var removed = _customers.HardDelete(Customer.Id);
            Log.Warning(
                "Manager {User} hard-deleted {CustomerId} ({Name}); {Removed} ledger lines wiped",
                _session.LoggedInUsername, Customer.Id, Customer.Name, removed);
            _dialogs.Info(
                "تم الحذف",
                $"تم حذف العميل نهائياً.\nعدد قيود السجل التي تم مسحها: {removed}");
            _nav.Show<CustomersListViewModel>();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Hard-delete failed for {CustomerId}", Customer.Id);
            _dialogs.Error("فشل الحذف", ex.Message);
        }
    }

    [RelayCommand]
    private void Back() => _nav.Show<CustomersListViewModel>();

    private static IEnumerable<HistoryGroup> GroupHistory(IReadOnlyList<PointEntry> raw)
    {
        // Entries produced by one PointsEngine.Earn() call share request.At exactly
        // (verified in PointsEngine.cs) — grouping by identical Ts is exact.
        // Non-visit standalone entries (Redeem, Expire, Adjust) become singleton groups.
        var byTs = raw
            .GroupBy(e => e.Ts)
            .OrderByDescending(g => g.Key);

        foreach (var g in byTs)
        {
            var entries = g.OrderBy(e => (int)e.Type).ToList();
            var hasVisit = entries.Any(e => e.Type == EntryType.Visit);
            var total = entries.Sum(e => e.Points);

            string header;
            if (hasVisit)
            {
                header = "زيارة";
            }
            else if (entries.Count == 1)
            {
                header = HeaderFor(entries[0].Type);
            }
            else
            {
                header = HeaderFor(entries[0].Type);
            }

            yield return new HistoryGroup(g.Key, header, total, entries);
        }
    }

    private static string HeaderFor(EntryType type) => type switch
    {
        EntryType.Visit => "زيارة",
        EntryType.Invoice => "فاتورة",
        EntryType.Referral => "توصية",
        EntryType.Redeem => "استبدال",
        EntryType.Expire => "انتهاء صلاحية",
        EntryType.Adjust => "تعديل يدوي",
        _ => type.ToString()
    };
}
