using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.App.Services;
using SkyLoyalty.Data;
using SkyLoyalty.Domain;
using SkyLoyalty.Services;
using SkyLoyalty.Services.Auth;

namespace SkyLoyalty.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IJsonStore _store;
    private readonly IDialogService _dialogs;
    private readonly IAuthService _auth;
    private readonly SessionContext _session;

    public SettingsViewModel(IJsonStore store, IDialogService dialogs, IAuthService auth, SessionContext session)
    {
        _store = store;
        _dialogs = dialogs;
        _auth = auth;
        _session = session;
        Load();
    }

    // Shop settings
    [ObservableProperty] private string _shopWaNumber = string.Empty;
    [ObservableProperty] private string _branchId = string.Empty;
    [ObservableProperty] private string _dataRoot = string.Empty;
    [ObservableProperty] private string _backupSecondaryPath = string.Empty;
    [ObservableProperty] private int _managerPinThreshold = 200;
    [ObservableProperty] private RuleSet? _rules;

    // Manager credential change (requires re-entering current password)
    [ObservableProperty] private string _managerCurrentPassword = string.Empty;
    [ObservableProperty] private string _managerNewUsername = string.Empty;
    [ObservableProperty] private string _managerNewPassword = string.Empty;

    // Cashier credential change
    [ObservableProperty] private string _cashierNewUsername = string.Empty;
    [ObservableProperty] private string _cashierNewPassword = string.Empty;

    // Manager PIN change
    [ObservableProperty] private string _newManagerPin = string.Empty;

    // Current usernames for display
    [ObservableProperty] private string _currentCashierUsername = string.Empty;
    [ObservableProperty] private string _currentManagerUsername = string.Empty;

    // Default-credential warnings
    [ObservableProperty] private bool _isDefaultCashier;
    [ObservableProperty] private bool _isDefaultManager;
    [ObservableProperty] private bool _isDefaultPin;

    public bool HasAnyDefault => IsDefaultCashier || IsDefaultManager || IsDefaultPin;

    public SessionContext Session => _session;

    partial void OnIsDefaultCashierChanged(bool value) => OnPropertyChanged(nameof(HasAnyDefault));
    partial void OnIsDefaultManagerChanged(bool value) => OnPropertyChanged(nameof(HasAnyDefault));
    partial void OnIsDefaultPinChanged(bool value) => OnPropertyChanged(nameof(HasAnyDefault));

    private void Load()
    {
        var s = _store.LoadSettings();
        ShopWaNumber = s.ShopWaNumber;
        BranchId = s.BranchId;
        DataRoot = s.DataRoot;
        BackupSecondaryPath = s.Backup?.SecondaryPath ?? string.Empty;
        ManagerPinThreshold = s.Redemption?.ManagerPinThreshold ?? 200;
        Rules = _store.LoadRules();

        CurrentCashierUsername = s.Auth?.Cashier?.Username ?? "—";
        CurrentManagerUsername = s.Auth?.Manager?.Username ?? "—";

        // Default detection is a login attempt against the known defaults.
        IsDefaultCashier = _auth
            .Authenticate(FirstRunBootstrap.DefaultCashierUsername, FirstRunBootstrap.DefaultCashierPassword)
            .Success;
        IsDefaultManager = _auth
            .Authenticate(FirstRunBootstrap.DefaultManagerUsername, FirstRunBootstrap.DefaultManagerPassword)
            .Success;
        IsDefaultPin = _auth.Authenticate(FirstRunBootstrap.DefaultManagerPin) == Role.Manager;
    }

    [RelayCommand]
    private void SaveShopSettings()
    {
        if (!RequireManager()) return;

        var s = _store.LoadSettings();
        var updated = s with
        {
            ShopWaNumber = ShopWaNumber,
            BranchId = BranchId,
            Backup = (s.Backup ?? new BackupConfig("")) with { SecondaryPath = BackupSecondaryPath },
            Redemption = new RedemptionPolicy(ManagerPinThreshold)
        };
        WriteSettings(updated);
        _dialogs.Info("تم", "تم حفظ الإعدادات.");
    }

    [RelayCommand]
    private void SetManagerCredentials()
    {
        if (!RequireManager()) return;
        if (string.IsNullOrWhiteSpace(ManagerNewUsername) || ManagerNewUsername.Length < 3)
        {
            _dialogs.Error("خطأ", "اسم المستخدم يجب أن يكون 3 أحرف على الأقل.");
            return;
        }
        if (string.IsNullOrWhiteSpace(ManagerNewPassword) || ManagerNewPassword.Length < 4)
        {
            _dialogs.Error("خطأ", "كلمة المرور يجب أن تكون 4 أحرف على الأقل.");
            return;
        }
        // Verify current password
        var current = _store.LoadSettings().Auth?.Manager?.Username ?? string.Empty;
        var check = _auth.Authenticate(current, ManagerCurrentPassword);
        if (check.Role != Role.Manager)
        {
            _dialogs.Error("خطأ", "كلمة المرور الحالية غير صحيحة.");
            return;
        }

        var (hash, salt) = AuthService.HashCredential(ManagerNewPassword);
        var s = _store.LoadSettings();
        var auth = s.Auth ?? new AuthConfig(null, null, null, null);
        auth = auth with { Manager = new UserAccount(ManagerNewUsername.Trim(), hash, salt) };
        WriteSettings(s with { Auth = auth });

        ManagerCurrentPassword = ManagerNewPassword = string.Empty;
        ManagerNewUsername = string.Empty;
        Load();
        _dialogs.Info("تم", "تم تحديث بيانات المدير.");
    }

    [RelayCommand]
    private void SetCashierCredentials()
    {
        if (!RequireManager()) return;
        if (string.IsNullOrWhiteSpace(CashierNewUsername) || CashierNewUsername.Length < 3)
        {
            _dialogs.Error("خطأ", "اسم المستخدم يجب أن يكون 3 أحرف على الأقل.");
            return;
        }
        if (string.IsNullOrWhiteSpace(CashierNewPassword) || CashierNewPassword.Length < 4)
        {
            _dialogs.Error("خطأ", "كلمة المرور يجب أن تكون 4 أحرف على الأقل.");
            return;
        }

        var (hash, salt) = AuthService.HashCredential(CashierNewPassword);
        var s = _store.LoadSettings();
        var auth = s.Auth ?? new AuthConfig(null, null, null, null);
        auth = auth with { Cashier = new UserAccount(CashierNewUsername.Trim(), hash, salt) };
        WriteSettings(s with { Auth = auth });

        CashierNewUsername = CashierNewPassword = string.Empty;
        Load();
        _dialogs.Info("تم", "تم تحديث بيانات الصراف.");
    }

    [RelayCommand]
    private void SetManagerPin()
    {
        if (!RequireManager()) return;
        if (string.IsNullOrWhiteSpace(NewManagerPin) || NewManagerPin.Length < 4)
        {
            _dialogs.Error("خطأ", "يجب أن يكون الرمز 4 خانات على الأقل.");
            return;
        }
        var (hash, salt) = AuthService.HashCredential(NewManagerPin);
        var s = _store.LoadSettings();
        var auth = s.Auth ?? new AuthConfig(null, null, null, null);
        WriteSettings(s with { Auth = auth with { ManagerPinHash = hash, ManagerPinSalt = salt } });
        NewManagerPin = string.Empty;
        Load();
        _dialogs.Info("تم", "تم تحديث رمز المدير.");
    }

    [RelayCommand]
    private void RunBackupNow()
    {
        if (!RequireManager()) return;
        var backup = new BackupService(DataRoot);
        try
        {
            var path = backup.RunNightlyBackup(DateTimeOffset.Now);
            backup.MirrorToSecondary(path, string.IsNullOrWhiteSpace(BackupSecondaryPath) ? null : BackupSecondaryPath);
            _dialogs.Info("تم", $"تم الحفظ إلى:\n{path}");
        }
        catch (Exception ex)
        {
            _dialogs.Error("فشل الحفظ", ex.Message);
        }
    }

    private bool RequireManager()
    {
        if (_session.IsManager) return true;
        _dialogs.Error("رفض", "هذه العملية تتطلب دخول المدير أولاً.");
        return false;
    }

    private void WriteSettings(Settings settings)
    {
        var configDir = Path.Combine(settings.DataRoot, "config");
        Directory.CreateDirectory(configDir);
        var path = Path.Combine(configDir, "settings.json");
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        });
        File.WriteAllText(path, json);
    }
}
