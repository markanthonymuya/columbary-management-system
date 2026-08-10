using System.Globalization;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class VoucherEditWindow : Window
{
    private readonly IVoucherService _service;
    private readonly AuthenticatedUser _user;
    private readonly OrganizationProfile? _organization;
    private readonly DepositEntry? _deposit;
    private readonly CashVoucherEntry? _cash;
    private readonly ObservableCollection<CheckVoucherLineEdit> _additionalLines=[];
    private readonly DataGridComboBoxColumn _lineAccountColumn=new(){Header="Debit Account — type code",SelectedValuePath="Code",DisplayMemberPath="Display",SelectedValueBinding=new System.Windows.Data.Binding(nameof(CheckVoucherLineEdit.AccountCode)){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},EditingElementStyle=(Style)System.Windows.Application.Current.FindResource("AccountCodeEditingComboBoxStyle"),Width=285};
    private readonly TextBox _totalCheckAmount=new(){IsReadOnly=true,FontWeight=FontWeights.Bold,Background=System.Windows.Media.Brushes.WhiteSmoke};

    public VoucherEditWindow(IVoucherService service, AuthenticatedUser user, DepositEntry item, OrganizationProfile? organization = null)
    {
        _service=service;_user=user;_deposit=item;_organization=organization;InitializeComponent();
        DeleteButton.Visibility=ReprintCheckButton.Visibility=Visibility.Collapsed;
        CancelDocumentButton.Visibility=user.Role==UserRole.Administrator&&item.Status!="Cancelled"?Visibility.Visible:Visibility.Collapsed;
        TitleText.Text="Edit Deposit Voucher";CashFields.Visibility=Visibility.Collapsed;NumberBox.Text=item.DocumentNumber;
        DateBox.SelectedDate=item.Date.ToDateTime(TimeOnly.MinValue);DepositTypeBox.Text=item.DepositType;DestinationBox.Text=item.Destination;
        ProofBox.Text=item.ProofReference??"";AmountBox.Text=item.Amount.ToString("N2");DetailsBox.Text=item.Remarks??"";
    }

    public VoucherEditWindow(IVoucherService service, AuthenticatedUser user, CashVoucherEntry item, OrganizationProfile? organization = null)
    {
        _service=service;_user=user;_cash=item;_organization=organization;InitializeComponent();ConfigureExpenseLines();
        DeleteButton.Visibility=ReprintCheckButton.Visibility=user.Role==UserRole.Administrator?Visibility.Visible:Visibility.Collapsed;
        CancelDocumentButton.Visibility=user.Role==UserRole.Administrator&&item.Status!="Cancelled"?Visibility.Visible:Visibility.Collapsed;
        TitleText.Text="Edit Check Voucher";DepositFields.Visibility=Visibility.Collapsed;NumberBox.Text=item.DocumentNumber;
        DateBox.SelectedDate=item.Date.ToDateTime(TimeOnly.MinValue);PayeeBox.Text=item.Payee;CheckBox.Text=item.CheckNumber??"";
        BankBox.Text=item.BankAccount??"";DetailsBox.Text=item.Particulars;AmountLabel.Visibility=Visibility.Collapsed;AmountBox.Visibility=Visibility.Collapsed;
        Loaded+=async(_,_)=>{var accounts=await _service.GetVoucherAccountCodesAsync();_lineAccountColumn.ItemsSource=accounts;var savedLines=await _service.GetCashVoucherLinesAsync(item.Id);var lines=savedLines.Count>0?savedLines:[new CheckVoucherExpenseLine(item.AccountCode,item.AccountName,item.Particulars,item.Amount)];foreach(var line in lines){var edit=new CheckVoucherLineEdit{AccountCode=line.AccountCode,Description=line.Description,Amount=line.Amount};WatchLine(edit);_additionalLines.Add(edit);}UpdateTotal();};
    }

    private void ConfigureExpenseLines()
    {
        var grid=new DataGrid{Height=220,AutoGenerateColumns=false,CanUserAddRows=false,ItemsSource=_additionalLines,Margin=new Thickness(0,5,0,5)};grid.Columns.Add(new DataGridTextColumn{Header="Details",Binding=new System.Windows.Data.Binding(nameof(CheckVoucherLineEdit.Description)){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},Width=new DataGridLength(1,DataGridLengthUnitType.Star)});grid.Columns.Add(_lineAccountColumn);grid.Columns.Add(new DataGridTextColumn{Header="DR Amount",Binding=new System.Windows.Data.Binding(nameof(CheckVoucherLineEdit.Amount)){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged,StringFormat="N2"},Width=105});var add=new Button{Content="Add Expense Line",Background=System.Windows.Media.Brushes.SteelBlue,Foreground=System.Windows.Media.Brushes.White};add.Click+=(_,_)=>{var line=new CheckVoucherLineEdit();WatchLine(line);_additionalLines.Add(line);UpdateTotal();};var remove=new Button{Content="Remove Selected Line",Margin=new Thickness(8,3,0,3)};remove.Click+=(_,_)=>{if(grid.SelectedItem is CheckVoucherLineEdit line){_additionalLines.Remove(line);UpdateTotal();}};var actions=new WrapPanel();actions.Children.Add(add);actions.Children.Add(remove);var block=new StackPanel{Margin=new Thickness(0,9,0,0)};block.Children.Add(new TextBlock{Text="Expense Breakdown",FontWeight=FontWeights.SemiBold});block.Children.Add(grid);block.Children.Add(new TextBlock{Text="Total Check Amount",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,2)});block.Children.Add(_totalCheckAmount);block.Children.Add(actions);CashFields.Children.Add(block);
    }
    private void WatchLine(CheckVoucherLineEdit line)=>line.PropertyChanged+=(_,_)=>Dispatcher.BeginInvoke(new Action(UpdateTotal));
    private void UpdateTotal()=>_totalCheckAmount.Text=_additionalLines.Sum(x=>x.Amount).ToString("N2");

    private async void Save_Click(object sender, RoutedEventArgs e) => await SaveAsync(false);
    private async void SavePrint_Click(object sender, RoutedEventArgs e) => await SaveAsync(true);
    private void ReprintCheck_Click(object sender,RoutedEventArgs e)
    {
        try{if(_cash is null||DateBox.SelectedDate is not{} selectedDate)throw new InvalidOperationException("The Check Voucher and date are required.");var amount=_additionalLines.Sum(x=>x.Amount);if(amount<=0)throw new InvalidOperationException("The Check Voucher must have a positive total amount.");var current=_cash with{DocumentNumber=NumberBox.Text,Date=DateOnly.FromDateTime(selectedDate),Payee=PayeeBox.Text,CheckNumber=CheckBox.Text,BankAccount=BankBox.Text,Amount=amount};var dialog=new CheckDateWindow(current.Date,current.Payee){Owner=this};if(dialog.ShowDialog()==true)CheckPrinter.Preview(current with{Payee=dialog.PayeeName},dialog.PaymentDate,this);}catch(Exception ex){MessageBox.Show(ex.Message,"Unable to reprint check",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private async void Delete_Click(object sender,RoutedEventArgs e)
    {
        try{if(_cash is null)throw new InvalidOperationException("The Check Voucher is unavailable.");var prompt=new TextPromptWindow("Delete Check Voucher",$"Reason for deleting {_cash.DocumentNumber}"){Owner=this};if(prompt.ShowDialog()!=true)return;if(MessageBox.Show($"Permanently delete {_cash.DocumentNumber}?\n\nIts accounting journal will also be removed and this CV number can be used again.","Confirm deletion",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;await _service.DeleteCashVoucherAsync(_cash.Id,prompt.Value,_user);AccountingDataChanged.Notify();DialogResult=true;}catch(Exception ex){MessageBox.Show(ex.Message,"Unable to delete Check Voucher",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }

    private async void CancelDocument_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var number=_deposit?.DocumentNumber??_cash?.DocumentNumber??"document";
            var prompt=new TextPromptWindow("Cancel Voucher",$"Reason for cancelling {number}"){Owner=this};
            if(prompt.ShowDialog()!=true)return;
            if(MessageBox.Show($"Mark {number} as CANCELLED?\n\nIt will remain visible and its number will stay reserved.","Confirm cancellation",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
            if(_deposit is not null)await _service.CancelDepositAsync(_deposit.Id,prompt.Value,_user);else if(_cash is not null)await _service.CancelCashVoucherAsync(_cash.Id,prompt.Value,_user);
            AccountingDataChanged.Notify();DialogResult=true;
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Unable to cancel voucher",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }

    private async Task SaveAsync(bool print)
    {
        try
        {
            if(DateBox.SelectedDate is not{} selectedDate)throw new InvalidOperationException("Voucher date is required.");
            if(print&&_organization is null)throw new InvalidOperationException("Organization information is unavailable for printing.");
            var date=DateOnly.FromDateTime(selectedDate);
            if(_deposit is not null)
            {
                if(!decimal.TryParse(AmountBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var amount))throw new InvalidOperationException("Enter a valid amount.");
                var updated=new DepositEntry(_deposit.Id,NumberBox.Text,date,DepositTypeBox.Text,DestinationBox.Text,ProofBox.Text,amount,DetailsBox.Text,_deposit.RecordedBy);
                await _service.UpdateDepositAsync(new(_deposit.Id,updated.DocumentNumber,date,updated.DepositType,updated.Destination,updated.ProofReference,amount,updated.Remarks),_user);
                if(print)new PrintPreviewWindow(DepositVoucherDocument.Create(updated,_organization!),$"Deposit Voucher {updated.DocumentNumber}"){Owner=this}.ShowDialog();
            }
            else
            {
                if(_cash is null)throw new InvalidOperationException("The check voucher is unavailable.");
                var entered=_additionalLines.Where(x=>x.Amount>0||!string.IsNullOrWhiteSpace(x.AccountCode)||!string.IsNullOrWhiteSpace(x.Description)).ToList();
                if(entered.Count==0)throw new InvalidOperationException("Add at least one debit breakdown line.");
                if(entered.Any(x=>x.Amount<=0||string.IsNullOrWhiteSpace(x.AccountCode)||string.IsNullOrWhiteSpace(x.Description)))throw new InvalidOperationException("Complete every expense line.");
                var options=(_lineAccountColumn.ItemsSource as IEnumerable<AccountCodeOption>)?.ToList()??[];
                IReadOnlyList<CheckVoucherExpenseLine> expenseLines=entered.Select(x=>new CheckVoucherExpenseLine(x.AccountCode!,options.FirstOrDefault(a=>a.Code==x.AccountCode)?.Name??x.AccountCode!,x.Description!,x.Amount)).ToList();
                await _service.UpdateItemizedCashVoucherAsync(_cash.Id,NumberBox.Text,date,PayeeBox.Text,CheckBox.Text,BankBox.Text,expenseLines,_user);
                if(print)
                {
                    var first=expenseLines[0];var updated=_cash with{DocumentNumber=NumberBox.Text,Date=date,Payee=PayeeBox.Text,AccountCode=first.AccountCode,AccountName=first.AccountName,Particulars=DetailsBox.Text,CheckNumber=CheckBox.Text,BankAccount=BankBox.Text,Amount=expenseLines.Sum(x=>x.Amount),ExpenseLines=expenseLines};
                    if(!CashVoucherDesignerPrinter.Preview(updated,_organization!,this))new PrintPreviewWindow(CashVoucherDocument.Create(updated,_organization!),$"Check Voucher {updated.DocumentNumber}"){Owner=this}.ShowDialog();
                }
            }
            DialogResult=true;
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Unable to edit voucher",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
}
