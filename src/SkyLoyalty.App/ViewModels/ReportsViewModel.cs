using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.Data;
using SkyLoyalty.Domain;
using SkyLoyalty.Services.Customers;

namespace SkyLoyalty.App.ViewModels;

public sealed record DailyReportRow(DateTime Day, int Visits, int Invoices, decimal InvoiceTotal, int PointsAwarded, int PointsRedeemed);
public sealed record TopCustomerRow(Customer Customer, int Points, int Visits);
public sealed record ReferralRow(Customer Referrer, int RefereesRegistered, int RefereesActivated, int PointsPaid);

public sealed partial class ReportsViewModel : ObservableObject
{
    private readonly IJsonStore _store;
    private readonly ICustomerService _customers;
    private readonly PointsEngineFactory _engineFactory;
    private readonly IDialogService _dialogs;

    public ReportsViewModel(
        IJsonStore store,
        ICustomerService customers,
        PointsEngineFactory engineFactory,
        IDialogService dialogs)
    {
        _store = store;
        _customers = customers;
        _engineFactory = engineFactory;
        _dialogs = dialogs;

        Month = DateTimeOffset.Now;
        Refresh();
    }

    [ObservableProperty] private DateTimeOffset _month;

    public ObservableCollection<DailyReportRow> Daily { get; } = new();
    public ObservableCollection<TopCustomerRow> Top { get; } = new();
    public ObservableCollection<ReferralRow> Referrals { get; } = new();

    [ObservableProperty] private int _monthlyVisits;
    [ObservableProperty] private int _monthlyPointsAwarded;
    [ObservableProperty] private int _monthlyPointsRedeemed;
    [ObservableProperty] private decimal _monthlyInvoiceTotal;
    [ObservableProperty] private int _monthlyLiability;

    partial void OnMonthChanged(DateTimeOffset value) => Refresh();

    [RelayCommand]
    private void PreviousMonth() { Month = Month.AddMonths(-1); }

    [RelayCommand]
    private void NextMonth() { Month = Month.AddMonths(1); }

    [RelayCommand]
    private void Refresh()
    {
        var entries = _store.ReadLedgerMonth(Month.Year, Month.Month);
        var all = _customers.All();

        Daily.Clear();
        foreach (var g in entries.GroupBy(e => e.Ts.Date).OrderBy(g => g.Key))
        {
            var visits = g.Count(e => e.Type == EntryType.Visit);
            var invoices = g.Count(e => e.Type == EntryType.Invoice);
            var invTotal = g.Where(e => e.Type == EntryType.Invoice)
                .Select(e => e.Invoice ?? 0m).Sum();
            var awarded = g.Where(e => e.Points > 0).Sum(e => e.Points);
            var redeemed = g.Where(e => e.Type == EntryType.Redeem).Sum(e => -e.Points);
            Daily.Add(new DailyReportRow(g.Key, visits, invoices, invTotal, awarded, redeemed));
        }

        MonthlyVisits = Daily.Sum(r => r.Visits);
        MonthlyPointsAwarded = Daily.Sum(r => r.PointsAwarded);
        MonthlyPointsRedeemed = Daily.Sum(r => r.PointsRedeemed);
        MonthlyInvoiceTotal = Daily.Sum(r => r.InvoiceTotal);

        var engine = _engineFactory.Create();
        MonthlyLiability = all.Sum(c => engine.Balance(c.Id));

        Top.Clear();
        foreach (var c in all.OrderByDescending(c => engine.Balance(c.Id)).Take(20))
        {
            var visits = 0;
            var now = DateTimeOffset.Now;
            for (var i = 0; i < 12; i++)
            {
                var w = now.AddMonths(-i);
                visits += _store.ReadLedgerMonth(w.Year, w.Month)
                    .Count(e => e.CustomerId == c.Id && e.Type == EntryType.Visit);
            }
            Top.Add(new TopCustomerRow(c, engine.Balance(c.Id), visits));
        }

        Referrals.Clear();
        var byReferrer = all.Where(c => c.ReferredBy is not null)
            .GroupBy(c => c.ReferredBy!);
        foreach (var g in byReferrer)
        {
            var referrer = _customers.FindById(g.Key);
            if (referrer is null) continue;

            var activated = g.Count(referee => _store.ReadLedgerMonth(DateTimeOffset.Now.Year, DateTimeOffset.Now.Month)
                                                     .Any(e => e.CustomerId == referee.Id && e.Type == EntryType.Visit));
            var paidToReferrer = 0;
            for (var i = 0; i < 12; i++)
            {
                var w = DateTimeOffset.Now.AddMonths(-i);
                paidToReferrer += _store.ReadLedgerMonth(w.Year, w.Month)
                    .Where(e => e.CustomerId == referrer.Id && e.Type == EntryType.Referral)
                    .Sum(e => e.Points);
            }

            Referrals.Add(new ReferralRow(referrer, g.Count(), activated, paidToReferrer));
        }
    }

    [RelayCommand]
    private void ExportDailyCsv()
    {
        var dlg = new SaveFileDialog
        {
            FileName = $"daily-{Month:yyyy-MM}.csv",
            Filter = "CSV|*.csv"
        };
        if (dlg.ShowDialog() != true) return;

        var sb = new StringBuilder();
        sb.AppendLine("Day,Visits,Invoices,InvoiceTotal,PointsAwarded,PointsRedeemed");
        foreach (var r in Daily)
        {
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{r.Day:yyyy-MM-dd},{r.Visits},{r.Invoices},{r.InvoiceTotal:F3},{r.PointsAwarded},{r.PointsRedeemed}"));
        }
        File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
        _dialogs.Info("تم التصدير", dlg.FileName);
    }
}
