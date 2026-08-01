using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkyLoyalty.App.Infrastructure;
using SkyLoyalty.Domain;
using SkyLoyalty.Services.Customers;

namespace SkyLoyalty.App.ViewModels;

public enum CustomerFilter { Active, Inactive, All }

public sealed partial class CustomersListViewModel : ObservableObject
{
    private const int PageSize = 25;

    private readonly ICustomerService _customers;
    private readonly INavigationService _nav;

    public CustomersListViewModel(ICustomerService customers, INavigationService nav)
    {
        _customers = customers;
        _nav = nav;
        Refresh();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPrevious))]
    [NotifyPropertyChangedFor(nameof(HasNext))]
    [NotifyPropertyChangedFor(nameof(PageIndicator))]
    private int _page;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageIndicator))]
    private int _totalPages;

    [ObservableProperty] private string _searchTerm = string.Empty;
    [ObservableProperty] private CustomerFilter _filter = CustomerFilter.Active;

    public ObservableCollection<Customer> Rows { get; } = new();

    public bool HasPrevious => Page > 0;
    public bool HasNext => Page + 1 < TotalPages;
    public string PageIndicator => TotalPages == 0
        ? "لا توجد نتائج"
        : $"{Page + 1} / {TotalPages}";

    partial void OnSearchTermChanged(string value) { Page = 0; Refresh(); }
    partial void OnFilterChanged(CustomerFilter value) { Page = 0; Refresh(); }

    [RelayCommand]
    private void Refresh()
    {
        var all = _customers.All();

        IEnumerable<Customer> filtered = Filter switch
        {
            CustomerFilter.Active => all.Where(c => c.Active),
            CustomerFilter.Inactive => all.Where(c => !c.Active),
            _ => all
        };

        if (!string.IsNullOrWhiteSpace(SearchTerm))
        {
            filtered = _customers.Search(SearchTerm, limit: 500);
            // Apply active/inactive filter to search results too.
            filtered = Filter switch
            {
                CustomerFilter.Active => filtered.Where(c => c.Active),
                CustomerFilter.Inactive => filtered.Where(c => !c.Active),
                _ => filtered
            };
        }

        var list = filtered.OrderByDescending(c => c.JoinedAt).ToList();
        TotalPages = list.Count == 0 ? 0 : (int)Math.Ceiling(list.Count / (double)PageSize);
        if (Page >= TotalPages) Page = Math.Max(0, TotalPages - 1);

        Rows.Clear();
        foreach (var c in list.Skip(Page * PageSize).Take(PageSize))
        {
            Rows.Add(c);
        }
    }

    [RelayCommand] private void NextPage() { if (HasNext) { Page++; Refresh(); } }
    [RelayCommand] private void PreviousPage() { if (HasPrevious) { Page--; Refresh(); } }

    [RelayCommand]
    private void SetFilterActive() => Filter = CustomerFilter.Active;
    [RelayCommand]
    private void SetFilterInactive() => Filter = CustomerFilter.Inactive;
    [RelayCommand]
    private void SetFilterAll() => Filter = CustomerFilter.All;

    [RelayCommand]
    private void OpenCustomer(Customer? c)
    {
        if (c is null) return;
        _nav.ShowCustomerProfile(c.Id);
    }

    [RelayCommand]
    private void NewCustomer() => _nav.Show<NewCustomerViewModel>();

    [RelayCommand]
    private void AppendDigit(string digit) { SearchTerm += digit; }

    [RelayCommand]
    private void Backspace()
    {
        if (SearchTerm.Length > 0) SearchTerm = SearchTerm[..^1];
    }

    [RelayCommand] private void ClearSearch() => SearchTerm = string.Empty;

    /// <summary>Called by MainWindow's keyboard-wedge scanner capture.</summary>
    public void HandleScannedPayload(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return;
        var code = ExtractCode(payload);
        if (code is null) return;
        var customer = _customers.FindByCode(code);
        if (customer is not null)
        {
            _nav.ShowCustomerProfile(customer.Id);
        }
    }

    private static string? ExtractCode(string payload)
    {
        var idx = payload.IndexOf("SKY-", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        var span = payload.AsSpan(idx);
        var end = 0;
        while (end < span.Length && (char.IsLetterOrDigit(span[end]) || span[end] == '-'))
        {
            end++;
        }
        return span[..end].ToString();
    }
}
