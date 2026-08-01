using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.App.Services;
using SkyLoyalty.Data;
using SkyLoyalty.Services;
using SkyLoyalty.Services.Customers;

namespace SkyLoyalty.App.ViewModels;

public sealed partial class NewCustomerViewModel : ObservableObject
{
    private readonly ICustomerService _customers;
    private readonly IQrService _qr;
    private readonly IWhatsAppService _wa;
    private readonly IJsonStore _store;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _nav;
    private readonly Settings _settings;
    private readonly LogoProvider _logo;

    public NewCustomerViewModel(
        ICustomerService customers,
        IQrService qr,
        IWhatsAppService wa,
        IJsonStore store,
        IDialogService dialogs,
        INavigationService nav,
        Settings settings,
        LogoProvider logo)
    {
        _customers = customers;
        _qr = qr;
        _wa = wa;
        _store = store;
        _dialogs = dialogs;
        _nav = nav;
        _settings = settings;
        _logo = logo;
    }

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _mobile = string.Empty;
    [ObservableProperty] private string _referrer = string.Empty;

    [RelayCommand]
    private void Register()
    {
        try
        {
            var referrer = string.IsNullOrWhiteSpace(Referrer) ? null : Referrer.Trim();
            var customer = _customers.Register(Name, Mobile, referrer);

            // Generate the branded QR PNG (Sky logo circle-masked in the center).
            var payload = _qr.EncodePayload(customer.Code, _settings.ShopWaNumber);
            var png = _qr.GenerateBrandedPng(payload, _logo.LoadPng());
            var qrPath = Path.Combine(_store.DataRoot, "qr", customer.Id + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(qrPath)!);
            File.WriteAllBytes(qrPath, png);

            Log.Information("Registered {CustomerId} ({Code}) — {Name}", customer.Id, customer.Code, customer.Name);

            // Fire the WhatsApp welcome (branded QR is already on disk).
            try
            {
                _wa.SendWelcome(customer, png, qrPath);
                _dialogs.Info(
                    "الباركود جاهز",
                    "تم فتح واتساب ونسخ الباركود.\n" +
                    "اضغط Enter لإرسال الرسالة، ثم Ctrl+V و Enter لإرسال صورة الباركود.");
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "WhatsApp delivery failed for {CustomerId}", customer.Id);
                _dialogs.Info("تمت الإضافة",
                    $"تم تسجيل العميل. رمز العميل: {customer.Code}\nلم يتم فتح واتساب — تحقق من التطبيق يدوياً.");
            }

            _nav.ShowCustomerProfile(customer.Id);
        }
        catch (DuplicateMobileException)
        {
            _dialogs.Error("رقم مكرر", "هذا الرقم مسجل بالفعل.");
        }
        catch (FormatException ex)
        {
            _dialogs.Error("خطأ في الرقم", ex.Message);
        }
        catch (ArgumentException ex)
        {
            _dialogs.Error("بيانات ناقصة", ex.Message);
        }
    }

    [RelayCommand]
    private void Cancel() => _nav.Show<CustomersListViewModel>();
}
