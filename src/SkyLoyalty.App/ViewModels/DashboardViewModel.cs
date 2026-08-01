using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.Data;
using SkyLoyalty.Domain;
using SkyLoyalty.Services.Customers;

namespace SkyLoyalty.App.ViewModels;

public sealed record ActivityRow(DateTimeOffset Ts, string CustomerName, EntryType Type, int Points, string Note);

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly ICustomerService _customers;
    private readonly IJsonStore _store;
    private readonly PointsEngineFactory _engineFactory;
    private readonly INavigationService _nav;

    public DashboardViewModel(
        ICustomerService customers,
        IJsonStore store,
        PointsEngineFactory engineFactory,
        INavigationService nav)
    {
        _customers = customers;
        _store = store;
        _engineFactory = engineFactory;
        _nav = nav;
        Refresh();
    }

    [ObservableProperty] private int _todayVisits;
    [ObservableProperty] private int _activeCustomers;
    [ObservableProperty] private int _pointsLiability;
    [ObservableProperty] private int _pointsRedeemedThisMonth;
    [ObservableProperty] private decimal _revenueThisMonth;

    /// <summary>7-day visit trend as a comma-separated points string for a Polyline.</summary>
    [ObservableProperty] private string _sparklinePoints = string.Empty;

    /// <summary>7 daily counts for the label row underneath the sparkline.</summary>
    public ObservableCollection<int> WeeklyVisits { get; } = new();
    public ObservableCollection<string> WeeklyLabels { get; } = new();
    public ObservableCollection<ActivityRow> Recent { get; } = new();

    [RelayCommand] private void GoNewCustomer() => _nav.Show<NewCustomerViewModel>();
    [RelayCommand] private void GoCustomers() => _nav.Show<CustomersListViewModel>();

    [RelayCommand]
    private void Refresh()
    {
        var all = _customers.All();
        ActiveCustomers = all.Count(c => c.Active);

        var now = DateTimeOffset.Now;
        var thisMonth = _store.ReadLedgerMonth(now.Year, now.Month);
        var lastMonth = _store.ReadLedgerMonth(now.AddMonths(-1).Year, now.AddMonths(-1).Month);

        TodayVisits = thisMonth.Count(e => e.Type == EntryType.Visit && e.Ts.Date == now.Date);
        PointsRedeemedThisMonth = thisMonth
            .Where(e => e.Type == EntryType.Redeem)
            .Sum(e => -e.Points);
        RevenueThisMonth = thisMonth
            .Where(e => e.Type == EntryType.Invoice)
            .Sum(e => e.Invoice ?? 0m);

        var engine = _engineFactory.Create();
        PointsLiability = all.Sum(c => engine.Balance(c.Id));

        // 7-day sparkline
        WeeklyVisits.Clear();
        WeeklyLabels.Clear();
        var series = new int[7];
        for (var i = 6; i >= 0; i--)
        {
            var day = now.Date.AddDays(-i);
            var source = day.Month == now.Month ? thisMonth : lastMonth;
            var count = source.Count(e => e.Type == EntryType.Visit && e.Ts.Date == day);
            series[6 - i] = count;
            WeeklyVisits.Add(count);
            WeeklyLabels.Add(day.ToString("dd/MM"));
        }
        SparklinePoints = BuildSparkline(series);

        // Recent activity — last 20 across the current month
        Recent.Clear();
        var byId = all.ToDictionary(c => c.Id, c => c.Name);
        var recent = thisMonth
            .OrderByDescending(e => e.Ts)
            .Take(20)
            .Select(e => new ActivityRow(
                e.Ts,
                byId.TryGetValue(e.CustomerId, out var name) ? name : e.CustomerId,
                e.Type,
                e.Points,
                e.Note));
        foreach (var r in recent) Recent.Add(r);
    }

    private static string BuildSparkline(int[] series)
    {
        if (series.Length == 0) return string.Empty;
        var max = Math.Max(1, series.Max());
        var stepX = 200.0 / (series.Length - 1);
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < series.Length; i++)
        {
            var x = i * stepX;
            var y = 60 - (series[i] / (double)max) * 55;
            if (i > 0) sb.Append(' ');
            sb.Append(x.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            sb.Append(',');
            sb.Append(y.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }
}
