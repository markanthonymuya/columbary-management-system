using System.Windows;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class InvoiceManagerWindow:Window
{
 private readonly IFinancialService _financial;private readonly AuthenticatedUser _user;private readonly string _nicheCode;
 public InvoiceManagerWindow(IFinancialService financial,AuthenticatedUser user,string nicheCode){_financial=financial;_user=user;_nicheCode=nicheCode;InitializeComponent();Loaded+=async(_,_)=>await RefreshAsync();}
 private async Task RefreshAsync()=>InvoiceGrid.ItemsSource=await _financial.GetInvoicesAsync(_nicheCode);
 private async void Delete_Click(object sender,RoutedEventArgs e){try{if(InvoiceGrid.SelectedItem is not IssuedInvoiceItem item)throw new InvalidOperationException("Select an invoice first.");if(item.Status=="Deleted")throw new InvalidOperationException("This invoice has already been deleted.");var prompt=new TextPromptWindow("Delete Invoice",$"Reason for deleting {item.InvoiceNumber}"){Owner=this};if(prompt.ShowDialog()!=true)return;await _financial.DeleteInvoiceAsync(item.Id,prompt.Value,_user);await RefreshAsync();}catch(Exception ex){MessageBox.Show(ex.Message,"Delete invoice",MessageBoxButton.OK,MessageBoxImage.Warning);}}
 private void Close_Click(object sender,RoutedEventArgs e)=>Close();
}
