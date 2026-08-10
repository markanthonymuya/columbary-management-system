using System.Windows;
namespace Columbary.Desktop;
public partial class CheckDateWindow:Window
{
    public DateOnly PaymentDate=>DateOnly.FromDateTime(PaymentDateBox.SelectedDate??DateTime.Today);
    public string PayeeName=>PayeeBox.Text.Trim();
    public CheckDateWindow(DateOnly voucherDate,string payee)
    {
        InitializeComponent();PaymentDateBox.SelectedDate=voucherDate.ToDateTime(TimeOnly.MinValue);PayeeBox.Text=payee;PayeeBox.SelectAll();
    }
    private void Cancel_Click(object sender,RoutedEventArgs e)=>DialogResult=false;
    private void Print_Click(object sender,RoutedEventArgs e)
    {
        if(string.IsNullOrWhiteSpace(PayeeBox.Text)){MessageBox.Show("Enter the payee name to print on the check.","Payee required",MessageBoxButton.OK,MessageBoxImage.Warning);PayeeBox.Focus();return;}
        DialogResult=true;
    }
}
