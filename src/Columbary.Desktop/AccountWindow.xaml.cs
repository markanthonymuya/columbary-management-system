using System.Diagnostics;
using System.Text;
using System.Windows;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class AccountWindow:Window
{
    private readonly IFinancialService _financial;private readonly AuthenticatedUser _user;private readonly string _nicheCode;private readonly OrganizationProfile _organization;private AccountSnapshot? _account;
    public AccountWindow(IFinancialService financial,AuthenticatedUser user,string nicheCode,OrganizationProfile organization){_financial=financial;_user=user;_nicheCode=nicheCode;_organization=organization;InitializeComponent();DueDatePicker.SelectedDate=DateTime.Today.AddDays(30);Loaded+=async(_,_)=>await RefreshAsync();}
    private async Task RefreshAsync(){var account=await _financial.GetAccountAsync(_nicheCode);_account=account;AccountTitleText.Text=$"Invoice — {NicheCode.Describe(_nicheCode)}";CustomerText.Text=$"{account.CustomerName??"No active donor"}  •  Select one or more dues; if none is selected, all dues will be combined.";BalanceText.Text=Money(account.Balance);var dues=account.OpenReceivables??[];DueSummaryText.Text=dues.Count==0?"No outstanding charges. The donor account is fully settled.":$"{dues.Count} unpaid charge group{(dues.Count==1?"":"s")} available for invoicing";DuesGrid.ItemsSource=dues;InvoiceNumberText.Text=await _financial.SuggestInvoiceNumberAsync();}
    private async void CreateInvoice_Click(object sender,RoutedEventArgs e){try{if(_account is null)throw new InvalidOperationException("Donor account is not loaded.");var available=_account.OpenReceivables??[];var selected=DuesGrid.SelectedItems.OfType<ReceivableDueItem>().ToList();if(selected.Count==0)selected=available.ToList();if(selected.Count==0)throw new InvalidOperationException("There are no unpaid charges to invoice.");var invoiceDate=DateOnly.FromDateTime(DateTime.Today);var due=DateOnly.FromDateTime(DueDatePicker.SelectedDate??DateTime.Today.AddDays(30));var invoice=await _financial.CreateInvoiceAsync(_nicheCode,invoiceDate,due,selected.Select(x=>x.AccountCode).ToList(),_user);InvoiceDocument.ShowPreview(invoice,_organization,this);if(MessageBox.Show("Open the default email application with this invoice in the message text?","Email invoice",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)OpenEmail(invoice,_account.CustomerEmail);await RefreshAsync();}catch(Exception ex){MessageBox.Show(ex.Message,"Create invoice",MessageBoxButton.OK,MessageBoxImage.Warning);}}
    private void OpenEmail(DonorInvoice x,string? email){var message=InvoiceEmailTemplate.Create(x,_organization,_user.DisplayName);var uri=$"mailto:{Uri.EscapeDataString(email??"")}?subject={Uri.EscapeDataString(message.Subject)}&body={Uri.EscapeDataString(message.Body)}";Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
    private void ManageInvoices_Click(object sender,RoutedEventArgs e)=>new InvoiceManagerWindow(_financial,_user,_nicheCode){Owner=this}.ShowDialog();
    private void Close_Click(object sender,RoutedEventArgs e)=>Close();private static string Money(decimal value)=>value.ToString("₱#,##0.00");
}
