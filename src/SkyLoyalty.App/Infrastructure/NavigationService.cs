using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using SkyLoyalty.App.ViewModels;

namespace SkyLoyalty.App.Infrastructure;

public sealed class NavigationService : INavigationService
{
    private readonly IServiceProvider _services;
    private ObservableObject? _current;

    public NavigationService(IServiceProvider services)
    {
        _services = services;
    }

    public ObservableObject? Current
    {
        get => _current;
        private set
        {
            if (ReferenceEquals(_current, value)) return;
            _current = value;
            CurrentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? CurrentChanged;

    public void Show<TViewModel>() where TViewModel : ObservableObject
    {
        Current = _services.GetRequiredService<TViewModel>();
    }

    public void Show(ObservableObject viewModel)
    {
        Current = viewModel;
    }

    public void ShowCustomerProfile(string customerId)
    {
        var vm = _services.GetRequiredService<CustomerProfileViewModel>();
        vm.Load(customerId);
        Current = vm;
    }

    public void ShowRecordVisit(string customerId)
    {
        var vm = _services.GetRequiredService<RecordVisitViewModel>();
        vm.Load(customerId);
        Current = vm;
    }

    public void ShowRedeem(string customerId)
    {
        var vm = _services.GetRequiredService<RedeemViewModel>();
        vm.Load(customerId);
        Current = vm;
    }
}
