using System.Windows;
using System.Windows.Input;

namespace Columbary.Desktop;

public partial class DonationDateWindow:Window
{
 public DateOnly SelectedDate=>DateOnly.FromDateTime(DonationDatePicker.SelectedDate!.Value);
 public DonationDateWindow(DateOnly current){InitializeComponent();DonationDatePicker.SelectedDate=current.ToDateTime(TimeOnly.MinValue);Loaded+=(_,_)=>DonationDatePicker.Focus();}
 private void Save_Click(object sender,RoutedEventArgs e)=>Save();
 private void Window_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter){Save();e.Handled=true;}}
 private void Save(){if(DonationDatePicker.SelectedDate is null){MessageBox.Show("Select the corrected donation date.");return;}DialogResult=true;}
 private void Cancel_Click(object sender,RoutedEventArgs e)=>DialogResult=false;
}
