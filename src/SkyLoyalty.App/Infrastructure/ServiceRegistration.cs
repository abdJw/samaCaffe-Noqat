using Microsoft.Extensions.DependencyInjection;
using SkyLoyalty.App.Services;
using SkyLoyalty.App.ViewModels;
using SkyLoyalty.Data;
using SkyLoyalty.Data.Sqlite;
using SkyLoyalty.Services;
using SkyLoyalty.Services.Auth;
using SkyLoyalty.Services.Customers;
using SkyLoyalty.Services.Engine;
using SkyLoyalty.Services.Qr;
using SkyLoyalty.Services.WhatsApp;

namespace SkyLoyalty.App.Infrastructure;

public static class ServiceRegistration
{
    public static IServiceProvider Build(Settings settings)
    {
        var s = new ServiceCollection();

        // Storage — SQLite for customers + points ledger, JSON files for rules/settings.
        s.AddSingleton<IJsonStore>(_ => SqliteStore.Open(settings.DataRoot));
        s.AddSingleton<IBackupService>(_ => new BackupService(settings.DataRoot));
        s.AddSingleton(settings);

        // Services
        s.AddSingleton<ICustomerService, CustomerService>();
        s.AddSingleton<IQrService, QrService>();
        s.AddSingleton<IAuthConfig, SettingsAuthConfig>();
        s.AddSingleton<IAuthService, AuthService>();
        s.AddSingleton<IClipboard, WindowsClipboard>();
        s.AddSingleton<IWhatsAppService, WhatsAppService>();
        s.AddSingleton<LogoProvider>();

        // The engine is cheap to build — construct one per operation so it
        // sees a fresh snapshot (§Appendix B: pure over rules + ledger).
        s.AddTransient<PointsEngineFactory>();

        // App-level singletons
        s.AddSingleton<SessionContext>();
        s.AddSingleton<IDialogService, DialogService>();
        s.AddSingleton<INavigationService, NavigationService>();

        // ViewModels — Shell is a singleton, screens transient
        s.AddSingleton<ShellViewModel>();
        s.AddTransient<LoginViewModel>();
        s.AddTransient<DashboardViewModel>();
        s.AddTransient<CustomersListViewModel>();
        s.AddTransient<NewCustomerViewModel>();
        s.AddTransient<CustomerProfileViewModel>();
        s.AddTransient<RecordVisitViewModel>();
        s.AddTransient<RedeemViewModel>();
        s.AddTransient<ReportsViewModel>();
        s.AddTransient<SettingsViewModel>();
        s.AddTransient<PointsRulesViewModel>();

        return s.BuildServiceProvider();
    }
}
