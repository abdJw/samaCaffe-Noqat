using System.Windows.Controls;
using System.Windows.Input;
using SkyLoyalty.App.ViewModels;
using SkyLoyalty.Domain;

namespace SkyLoyalty.App.Views;

public partial class CustomersListView : System.Windows.Controls.UserControl
{
    public CustomersListView() => InitializeComponent();

    private void Grid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid
            && grid.SelectedItem is Customer c
            && DataContext is CustomersListViewModel vm)
        {
            vm.OpenCustomerCommand.Execute(c);
        }
    }
}
