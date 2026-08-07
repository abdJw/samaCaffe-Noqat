using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.Domain;
using SkyLoyalty.Services;
using SkyLoyalty.Services.Auth;

namespace SkyLoyalty.App.ViewModels;

public sealed partial class ShellViewModel : ObservableObject
{
    private readonly INavigationService _nav;
    private readonly IAuthService _auth;
    private readonly IDialogService _dialogs;

    public SessionContext Session { get; }

    /// <summary>Raised when the user clicks logout. App-level handler restarts login flow.</summary>
    public event EventHandler? LogoutRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentPageTitle))]
    [NotifyPropertyChangedFor(nameof(IsDashboardActive))]
    [NotifyPropertyChangedFor(nameof(IsCustomersActive))]
    [NotifyPropertyChangedFor(nameof(IsReportsActive))]
    [NotifyPropertyChangedFor(nameof(IsSettingsActive))]
    [NotifyPropertyChangedFor(nameof(IsPointsRulesActive))]
    private ObservableObject? _current;

    public ShellViewModel(
        INavigationService nav,
        IAuthService auth,
        IDialogService dialogs,
        SessionContext session)
    {
        _nav = nav;
        _auth = auth;
        _dialogs = dialogs;
        Session = session;

        _nav.CurrentChanged += (_, _) => Current = _nav.Current;
        _nav.Show<DashboardViewModel>();
    }

    public string CurrentPageTitle => Current switch
    {
        DashboardViewModel => "لوحة التحكم",
        CustomersListViewModel => "العملاء",
        NewCustomerViewModel => "إضافة عميل جديد",
        CustomerProfileViewModel => "ملف العميل",
        RecordVisitViewModel => "تسجيل زيارة",
        RedeemViewModel => "استبدال النقاط",
        ReportsViewModel => "التقارير",
        SettingsViewModel => "الإعدادات",
        PointsRulesViewModel => "قواعد النقاط",
        _ => string.Empty
    };

    public bool IsDashboardActive => Current is DashboardViewModel;
    public bool IsCustomersActive => Current is CustomersListViewModel or NewCustomerViewModel
                                             or CustomerProfileViewModel or RecordVisitViewModel
                                             or RedeemViewModel;
    public bool IsReportsActive => Current is ReportsViewModel;
    public bool IsSettingsActive => Current is SettingsViewModel;
    public bool IsPointsRulesActive => Current is PointsRulesViewModel;

    [RelayCommand] private void GoDashboard() => _nav.Show<DashboardViewModel>();
    [RelayCommand] private void GoCustomers() => _nav.Show<CustomersListViewModel>();
    [RelayCommand] private void GoReports() => _nav.Show<ReportsViewModel>();

    [RelayCommand]
    private void GoSettings()
    {
        if (!Session.IsManager)
        {
            _dialogs.Error("رفض", "هذه الشاشة تتطلب دخول المدير أولاً.");
            return;
        }
        _nav.Show<SettingsViewModel>();
    }

    [RelayCommand]
    private void GoPointsRules()
    {
        if (!Session.IsManager)
        {
            _dialogs.Error("رفض", "هذه الشاشة تتطلب دخول المدير أولاً.");
            return;
        }
        _nav.Show<PointsRulesViewModel>();
    }

    [RelayCommand]
    private void ElevateToManager()
    {
        var pin = _dialogs.PromptPin("رمز المدير");
        if (string.IsNullOrEmpty(pin)) return;
        var role = _auth.Authenticate(pin);
        if (role == Role.Manager)
        {
            Session.ElevateTo(Role.Manager);
            _dialogs.Info("تم", "أنت الآن في وضع المدير.");
        }
        else
        {
            _dialogs.Error("خطأ", "رمز غير صحيح.");
        }
    }

    [RelayCommand]
    private void Logout()
    {
        LogoutRequested?.Invoke(this, EventArgs.Empty);
    }
}
