using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class InvoiceEditWindow:Window
{
 private readonly IFinancialService _financial;private readonly AuthenticatedUser _user;private readonly Guid _invoiceId;
 private readonly ObservableCollection<InvoiceLineEditRow> _lines=[];
 public InvoiceEditWindow(IFinancialService financial,AuthenticatedUser user,ManagedInvoiceItem item)
 {
  _financial=financial;_user=user;_invoiceId=item.Id;InitializeComponent();TitleText.Text=$"Invoice {item.InvoiceNumber}";DonorText.Text=$"{item.DonorName} • Niche {item.NicheCode}";InvoiceDatePicker.SelectedDate=item.InvoiceDate.ToDateTime(TimeOnly.MinValue);DueDatePicker.SelectedDate=item.DueDate.ToDateTime(TimeOnly.MinValue);SelectStatus(item.Status);LinesGrid.ItemsSource=_lines;SaveButton.Visibility=user.Role==UserRole.Administrator&&item.Status!="Deleted"?Visibility.Visible:Visibility.Collapsed;Loaded+=LoadAsync;
 }
 private async void LoadAsync(object sender,RoutedEventArgs e){try{var invoice=await _financial.GetInvoiceAsync(_invoiceId);foreach(var x in invoice.Lines)_lines.Add(new(){AccountCode=x.AccountCode,Description=x.Description,Amount=x.Amount});}catch(Exception ex){MessageBox.Show(ex.Message,"Invoice details",MessageBoxButton.OK,MessageBoxImage.Warning);}}
 private async void Save_Click(object sender,RoutedEventArgs e)
 {
  try{LinesGrid.CommitEdit(DataGridEditingUnit.Row,true);var date=DateOnly.FromDateTime(InvoiceDatePicker.SelectedDate??throw new InvalidOperationException("Select the invoice date."));var due=DateOnly.FromDateTime(DueDatePicker.SelectedDate??throw new InvalidOperationException("Select the due date."));var status=(StatusBox.SelectedItem as ComboBoxItem)?.Content?.ToString()??"Issued";await _financial.UpdateInvoiceAsync(_invoiceId,date,due,status,_lines.Select(x=>new InvoiceLine(x.AccountCode??"",x.Description??"",x.Amount)).ToList(),_user);DialogResult=true;}catch(Exception ex){MessageBox.Show(ex.Message,"Unable to update invoice",MessageBoxButton.OK,MessageBoxImage.Warning);}
 }
 private void SelectStatus(string value)=>StatusBox.SelectedItem=StatusBox.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>x.Content?.ToString()==value);
 private void Close_Click(object sender,RoutedEventArgs e)=>Close();
}
public sealed class InvoiceLineEditRow{public string? AccountCode{get;set;}public string? Description{get;set;}public decimal Amount{get;set;}}
