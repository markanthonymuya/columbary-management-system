using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Columbary.Application;

namespace Columbary.Desktop;

public enum VoucherEntryMode{Deposit,Check,PettyCash}

public partial class VoucherEntryModal:Window
{
    private readonly IVoucherService _service;private readonly AuthenticatedUser _user;private readonly OrganizationProfile _organization;private readonly VoucherEntryMode _mode;
    private readonly ObservableCollection<CheckVoucherLineEdit> _lines=[];
    public bool Saved{get;private set;}
    public VoucherEntryModal(IVoucherService service,AuthenticatedUser user,OrganizationProfile organization,VoucherEntryMode mode)
    {
        _service=service;_user=user;_organization=organization;_mode=mode;InitializeComponent();DateBox.SelectedDate=DateTime.Today;BreakdownGrid.ItemsSource=_lines;
        HeadingText.Text=mode switch{VoucherEntryMode.Deposit=>"Prepare Deposit Voucher",VoucherEntryMode.Check=>"Prepare Check Voucher",_=>"Prepare Petty Cash Voucher"};
        HelpText.Text=mode switch{VoucherEntryMode.Deposit=>"Record the transfer from Cash on Hand to Cash in Bank.",VoucherEntryMode.Check=>"Add one row for each expense paid by this check.",_=>"Memorandum record; expenses post when replenished through a Check Voucher."};
        PayeePanel.Visibility=mode==VoucherEntryMode.Deposit?Visibility.Collapsed:Visibility.Visible;DepositPanel.Visibility=mode==VoucherEntryMode.Deposit?Visibility.Visible:Visibility.Collapsed;
        CheckPanel.Visibility=mode==VoucherEntryMode.Check?Visibility.Visible:Visibility.Collapsed;BreakdownPanel.Visibility=mode==VoucherEntryMode.Deposit?Visibility.Collapsed:Visibility.Visible;
        Loaded+=LoadAsync;
    }
    private async void LoadAsync(object sender,RoutedEventArgs e)
    {
        try
        {
            NumberBox.Text=_mode==VoucherEntryMode.PettyCash?await _service.SuggestPettyCashNumberAsync():await _service.SuggestDocumentNumberAsync(_mode==VoucherEntryMode.Check);
            if(_mode!=VoucherEntryMode.Deposit){AccountColumn.ItemsSource=await _service.GetVoucherAccountCodesAsync();AddLines(3);}
        }catch(Exception ex){Error(ex);}
    }
    private IReadOnlyList<CheckVoucherExpenseLine> CurrentLines()
    {
        var options=(AccountColumn.ItemsSource as IEnumerable<AccountCodeOption>)?.ToList()??[];var entered=_lines.Where(x=>x.Amount>0||!string.IsNullOrWhiteSpace(x.AccountCode)||!string.IsNullOrWhiteSpace(x.Description)).ToList();
        if(entered.Count==0||entered.Any(x=>x.Amount<=0||string.IsNullOrWhiteSpace(x.AccountCode)||string.IsNullOrWhiteSpace(x.Description)))throw new InvalidOperationException("Complete the description, expense account, and positive amount for every used line.");
        return entered.Select(x=>new CheckVoucherExpenseLine(x.AccountCode!,options.First(a=>a.Code==x.AccountCode).Name,x.Description!,x.Amount)).ToList();
    }
    private async Task SaveAsync(bool print)
    {
        try
        {
            if(DateBox.SelectedDate is not{} date)throw new InvalidOperationException("Date is required.");var day=DateOnly.FromDateTime(date);
            if(_mode==VoucherEntryMode.Deposit)
            {
                if(!decimal.TryParse(DepositAmountBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var amount)||amount<=0)throw new InvalidOperationException("Enter a valid positive amount.");
                var no=await _service.SaveDepositAsync(NumberBox.Text,day,DepositTypeBox.Text,DestinationBox.Text,ProofBox.Text,amount,RemarksBox.Text,_user);
                if(print)new PrintPreviewWindow(DepositVoucherDocument.Create(new(Guid.Empty,no,day,DepositTypeBox.Text,DestinationBox.Text,ProofBox.Text,amount,RemarksBox.Text,_user.DisplayName),_organization),$"Deposit Voucher {no}"){Owner=this}.ShowDialog();
            }
            else
            {
                var lines=CurrentLines();var no=_mode==VoucherEntryMode.Check
                    ?await _service.SaveItemizedCashVoucherAsync(NumberBox.Text,day,PayeeBox.Text,CheckNumberBox.Text,BankBox.Text,lines,_user)
                    :await _service.SaveItemizedPettyCashVoucherAsync(NumberBox.Text,day,PayeeBox.Text,lines,_user);
                if(print)
                {
                    if(_mode==VoucherEntryMode.Check)
                    {
                        var first=lines[0];var item=new CashVoucherEntry(Guid.Empty,no,day,PayeeBox.Text,first.AccountCode,first.AccountName,string.Join("; ",lines.Select(x=>x.Description)),CheckNumberBox.Text,BankBox.Text,lines.Sum(x=>x.Amount),_user.DisplayName,ExpenseLines:lines);
                        if(!CashVoucherDesignerPrinter.Preview(item,_organization,this))new PrintPreviewWindow(CashVoucherDocument.Create(item,_organization),$"Check Voucher {no}"){Owner=this}.ShowDialog();
                        if(MessageBox.Show($"Print the check for {item.Payee}?","Print check",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)
                        {var checkDate=new CheckDateWindow(day,item.Payee){Owner=this};if(checkDate.ShowDialog()==true)CheckPrinter.Preview(item with{Payee=checkDate.PayeeName},checkDate.PaymentDate,this);}
                    }
                    else
                    {
                        var first=lines[0];var item=new PettyCashVoucherEntry(Guid.Empty,no,day,PayeeBox.Text,first.AccountCode,first.AccountName,string.Join("; ",lines.Select(x=>x.Description)),lines.Sum(x=>x.Amount),_user.DisplayName,ExpenseLines:lines);
                        if(!PettyCashVoucherDesignerPrinter.Preview(item,_organization,this))new PrintPreviewWindow(PettyCashVoucherDocument.Create(item,_organization),$"Petty Cash Voucher {no}"){Owner=this}.ShowDialog();
                    }
                }
            }
            Saved=true;AccountingDataChanged.Notify();DialogResult=true;
        }catch(Exception ex){Error(ex);}
    }
    private async void Save_Click(object sender,RoutedEventArgs e)=>await SaveAsync(false);
    private async void SavePrint_Click(object sender,RoutedEventArgs e)=>await SaveAsync(true);
    private void AddLine_Click(object sender,RoutedEventArgs e)=>AddLines(1);
    private void RemoveLine_Click(object sender,RoutedEventArgs e){if(BreakdownGrid.SelectedItem is CheckVoucherLineEdit line&&_lines.Count>1)_lines.Remove(line);UpdateTotal();}
    private void AddLines(int count){for(var i=0;i<count;i++){var line=new CheckVoucherLineEdit();line.PropertyChanged+=(_,_)=>Dispatcher.BeginInvoke(new Action(UpdateTotal));_lines.Add(line);}UpdateTotal();}
    private void UpdateTotal(){try{TotalText.Text=$"TOTAL: ₱{_lines.Sum(x=>x.Amount):N2}";}catch{TotalText.Text="TOTAL: ₱0.00";}}
    private void Error(Exception ex)=>MessageBox.Show(ex.Message,"Prepare Voucher",MessageBoxButton.OK,MessageBoxImage.Warning);
}
