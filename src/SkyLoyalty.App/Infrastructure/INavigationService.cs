using CommunityToolkit.Mvvm.ComponentModel;

namespace SkyLoyalty.App.Infrastructure;

public interface INavigationService
{
    ObservableObject? Current { get; }
    event EventHandler? CurrentChanged;

    void Show<TViewModel>() where TViewModel : ObservableObject;
    void Show(ObservableObject viewModel);
    void ShowCustomerProfile(string customerId);
    void ShowRecordVisit(string customerId);
    void ShowRedeem(string customerId);
}
