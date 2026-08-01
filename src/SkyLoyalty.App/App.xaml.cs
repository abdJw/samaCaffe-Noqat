using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.App.Services;
using SkyLoyalty.App.ViewModels;
using SkyLoyalty.App.Views;
using SkyLoyalty.Data;
using SkyLoyalty.Services.Engine;

namespace SkyLoyalty.App;

public partial class App : System.Windows.Application
{
    public static IServiceProvider Services { get; private set; } = default!;

    protected override void OnStartup(StartupEventArgs e)
    {
        // §9.2 — Arabic culture for formatting; keep NumberSubstitution off so
        // phone numbers and invoice amounts stay Latin.
        var culture = new CultureInfo("ar-JO");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        var logDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SkyLoyalty", "logs");
        Directory.CreateDirectory(logDir);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                path: Path.Combine(logDir, "sky-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30)
            .CreateLogger();

        Log.Information("SkyLoyalty starting on {Machine} as {User}",
            Environment.MachineName, Environment.UserName);

        FirstRunBootstrap.Run();

        var store = new JsonStore(FirstRunBootstrap.SettingsSnapshot!.DataRoot);
        var settings = store.LoadSettings();

        Services = ServiceRegistration.Build(settings);

        // Explicit shutdown so logout can close MainWindow without exiting.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        RunStartupTasks(store, settings);

        base.OnStartup(e);

        ShowLoginThenMain();
    }

    private void ShowLoginThenMain()
    {
        var loginVm = Services.GetRequiredService<LoginViewModel>();
        loginVm.Username = string.Empty;
        loginVm.Password = string.Empty;
        loginVm.ErrorMessage = null;

        var login = new LoginWindow(loginVm);
        var ok = login.ShowDialog();
        if (ok != true || !loginVm.Succeeded)
        {
            Log.Information("Login cancelled — shutting down");
            Shutdown();
            return;
        }

        var shell = Services.GetRequiredService<ShellViewModel>();
        shell.LogoutRequested -= OnLogoutRequested;
        shell.LogoutRequested += OnLogoutRequested;

        var window = new MainWindow
        {
            DataContext = shell
        };
        MainWindow = window;
        window.Closed += (_, _) =>
        {
            // If the user just closed the window (X button) without logging
            // out, treat that as an exit.
            if (MainWindow == window)
            {
                Shutdown();
            }
        };
        window.Show();
    }

    private void OnLogoutRequested(object? sender, EventArgs e)
    {
        var session = Services.GetRequiredService<SessionContext>();
        session.Reset();

        var mw = MainWindow;
        MainWindow = null; // signal "logout close" to the Closed handler
        mw?.Close();

        Log.Information("User logged out");
        ShowLoginThenMain();
    }

    private static void RunStartupTasks(JsonStore store, Settings settings)
    {
        // Run any due expiries at startup (§6 expiry as a startup task).
        try
        {
            var factory = Services.GetRequiredService<PointsEngineFactory>();
            var engine = factory.Create();
            var expiries = engine.ComputeExpiries(DateTimeOffset.Now);
            foreach (var entry in expiries)
            {
                store.AppendLedger(entry);
            }
            if (expiries.Count > 0)
            {
                Log.Information("Applied {Count} expiry entries at startup", expiries.Count);
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Startup expiry task failed");
        }

        // Kick off a nightly backup if today's isn't there yet.
        try
        {
            var backup = Services.GetRequiredService<IBackupService>();
            var path = backup.RunNightlyBackup(DateTimeOffset.Now);
            var cfg = settings.Backup;
            if (cfg is not null)
            {
                backup.PruneOldBackups(DateTimeOffset.Now, cfg.DailyRetention, cfg.MonthlyRetention);
                backup.MirrorToSecondary(path, cfg.SecondaryPath);
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Startup backup failed");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("SkyLoyalty exiting");
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
