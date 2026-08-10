using System.Globalization;
using System.Windows;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class AcquisitionVerificationWindow:Window
{
 private readonly IFinancialService _financial;private readonly AuthenticatedUser _user;private readonly string _nicheCode;
 public AcquisitionVerificationWindow(IFinancialService financial,AuthenticatedUser user,string nicheCode){_financial=financial;_user=user;_nicheCode=nicheCode;InitializeComponent();}
 private async void Save_Click(object sender,RoutedEventArgs e){try{if(!decimal.TryParse(ContractBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var contract))throw new InvalidOperationException("Enter the verified contract amount.");if(!decimal.TryParse(PaidBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var paid))throw new InvalidOperationException("Enter the verified amount already paid, or zero.");DateOnly? date=PaymentDateBox.SelectedDate is{} d?DateOnly.FromDateTime(d):null;await _financial.VerifyAcquisitionPaymentAsync(_nicheCode,new(contract,paid,date,ReferenceBox.Text),_user);DialogResult=true;}catch(Exception ex){MessageBox.Show(ex.Message,"Verify acquisition payment",MessageBoxButton.OK,MessageBoxImage.Warning);}}
 private void Cancel_Click(object sender,RoutedEventArgs e)=>DialogResult=false;
}
