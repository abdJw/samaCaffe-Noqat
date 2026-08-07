using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.Data;
using SkyLoyalty.Domain;

namespace SkyLoyalty.App.ViewModels;

public sealed partial class PointsRulesViewModel : ObservableObject
{
    private readonly IJsonStore _store;
    private readonly IDialogService _dialogs;
    private readonly SessionContext _session;

    public PointsRulesViewModel(IJsonStore store, IDialogService dialogs, SessionContext session)
    {
        _store = store;
        _dialogs = dialogs;
        _session = session;
        Load();
    }

    public SessionContext Session => _session;

    // Welcome
    [ObservableProperty] private int _welcomePoints;

    // Visit
    [ObservableProperty] private int _visitPoints;
    [ObservableProperty] private int _visitCooldownMinutes;
    [ObservableProperty] private int _visitMaxPerDay;

    // Invoice (flat threshold bonus)
    [ObservableProperty] private decimal _invoiceThresholdAmount;
    [ObservableProperty] private int _invoiceBonusPoints;

    // Referral / friend invitation
    [ObservableProperty] private int _referralPoints;

    // Redeem
    [ObservableProperty] private int _redeemPointsPerDinar;
    [ObservableProperty] private int _redeemMinRedeem;

    // Tiers
    [ObservableProperty] private int _tierSilver;
    [ObservableProperty] private int _tierGold;
    [ObservableProperty] private int _tierPlatinum;

    // Expiry
    [ObservableProperty] private int _expiryMonths;
    [ObservableProperty] private int _expiryWarnDaysBefore;

    [RelayCommand]
    private void Load()
    {
        var r = _store.LoadRules();
        WelcomePoints = r.Welcome.Points;

        VisitPoints = r.Visit.Points;
        VisitCooldownMinutes = r.Visit.CooldownMinutes;
        VisitMaxPerDay = r.Visit.MaxPerDay;

        InvoiceThresholdAmount = r.Invoice.ThresholdAmount;
        InvoiceBonusPoints = r.Invoice.BonusPoints;

        ReferralPoints = r.Referral.Points;

        RedeemPointsPerDinar = r.Redeem.PointsPerDinar;
        RedeemMinRedeem = r.Redeem.MinRedeem;

        TierSilver = r.Tiers.TryGetValue("silver", out var s) ? s : 500;
        TierGold = r.Tiers.TryGetValue("gold", out var g) ? g : 1500;
        TierPlatinum = r.Tiers.TryGetValue("platinum", out var p) ? p : 4000;

        ExpiryMonths = r.Expiry.Months;
        ExpiryWarnDaysBefore = r.Expiry.WarnDaysBefore;
    }

    [RelayCommand]
    private void Save()
    {
        if (!_session.IsManager)
        {
            _dialogs.Error("رفض", "هذه العملية تتطلب دخول المدير أولاً.");
            return;
        }

        if (VisitPoints <= 0 || RedeemPointsPerDinar <= 0)
        {
            _dialogs.Error("قيمة غير صالحة", "قيم النقاط يجب أن تكون أكبر من صفر.");
            return;
        }

        if (WelcomePoints < 0 || InvoiceBonusPoints < 0 || InvoiceThresholdAmount < 0
            || ReferralPoints < 0
            || VisitCooldownMinutes < 0 || VisitMaxPerDay <= 0
            || RedeemMinRedeem <= 0 || ExpiryMonths <= 0 || ExpiryWarnDaysBefore < 0)
        {
            _dialogs.Error("قيمة غير صالحة", "قيم الحدود يجب أن تكون منطقية (لا تقبل السالب).");
            return;
        }

        if (!(TierSilver < TierGold && TierGold < TierPlatinum))
        {
            _dialogs.Error(
                "ترتيب المستويات غير صحيح",
                "يجب أن يكون: فضي < ذهبي < بلاتيني.");
            return;
        }

        var rules = new RuleSet(
            new WelcomeRule(WelcomePoints),
            new VisitRule(VisitPoints, VisitCooldownMinutes, VisitMaxPerDay),
            new InvoiceRule(InvoiceThresholdAmount, InvoiceBonusPoints),
            new ReferralRule(ReferralPoints),
            new RedeemRule(RedeemPointsPerDinar, RedeemMinRedeem),
            new Dictionary<string, int>
            {
                ["silver"] = TierSilver,
                ["gold"] = TierGold,
                ["platinum"] = TierPlatinum
            },
            new ExpiryRule(ExpiryMonths, ExpiryWarnDaysBefore));

        try
        {
            _store.SaveRules(rules);
            Log.Information("Points rules updated by {User}", _session.LoggedInUsername);
            _dialogs.Info("تم", "تم حفظ قواعد النقاط بنجاح.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to save rules.json");
            _dialogs.Error("فشل الحفظ", ex.Message);
        }
    }

    [RelayCommand]
    private void ResetToDefaults()
    {
        if (!_session.IsManager)
        {
            _dialogs.Error("رفض", "هذه العملية تتطلب دخول المدير أولاً.");
            return;
        }

        var packaged = Path.Combine(AppContext.BaseDirectory, "DefaultConfig", "rules.json");
        if (!File.Exists(packaged))
        {
            _dialogs.Error("خطأ", "الملف الافتراضي غير موجود.");
            return;
        }

        try
        {
            var text = File.ReadAllText(packaged);
            var r = JsonSerializer.Deserialize<RuleSet>(text, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
            });
            if (r is null)
            {
                _dialogs.Error("خطأ", "الملف الافتراضي غير صالح.");
                return;
            }

            WelcomePoints = r.Welcome.Points;
            VisitPoints = r.Visit.Points;
            VisitCooldownMinutes = r.Visit.CooldownMinutes;
            VisitMaxPerDay = r.Visit.MaxPerDay;
            InvoiceThresholdAmount = r.Invoice.ThresholdAmount;
            InvoiceBonusPoints = r.Invoice.BonusPoints;
            ReferralPoints = r.Referral.Points;
            RedeemPointsPerDinar = r.Redeem.PointsPerDinar;
            RedeemMinRedeem = r.Redeem.MinRedeem;
            TierSilver = r.Tiers.TryGetValue("silver", out var s) ? s : 500;
            TierGold = r.Tiers.TryGetValue("gold", out var g) ? g : 1500;
            TierPlatinum = r.Tiers.TryGetValue("platinum", out var p) ? p : 4000;
            ExpiryMonths = r.Expiry.Months;
            ExpiryWarnDaysBefore = r.Expiry.WarnDaysBefore;

            _dialogs.Info("تم", "تم تحميل القيم الافتراضية. اضغط \"حفظ\" لتثبيتها.");
        }
        catch (Exception ex)
        {
            _dialogs.Error("خطأ في التحميل", ex.Message);
        }
    }
}
