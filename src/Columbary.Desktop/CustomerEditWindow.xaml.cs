using System.Windows;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class CustomerEditWindow : Window
{
    private readonly ICoreRecordsService _records; private readonly AuthenticatedUser _user; private readonly Guid _customerId;
    public CustomerEditWindow(ICoreRecordsService records, AuthenticatedUser user, NicheProfile profile)
    {
        _records=records;_user=user;_customerId=profile.CustomerId??throw new InvalidOperationException("No donor is assigned.");InitializeComponent();
        NameBox.Text=profile.CustomerName;ContactBox.Text=profile.ContactNumber;EmailBox.Text=profile.Email;AddressBox.Text=profile.Address;RemarksBox.Text=profile.CustomerRemarks;
    }
    private async void Save_Click(object sender,RoutedEventArgs e){try{await _records.UpdateCustomerAsync(new UpdateCustomerRequest(_customerId,NameBox.Text,ContactBox.Text,EmailBox.Text,AddressBox.Text,RemarksBox.Text),_user);DialogResult=true;}catch(Exception ex){MessageBox.Show(ex.Message,"Unable to update donor",MessageBoxButton.OK,MessageBoxImage.Warning);}}
    private void Cancel_Click(object sender,RoutedEventArgs e)=>Close();
}
