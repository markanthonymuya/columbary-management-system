using System.Globalization;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class TransactionEntryWindow : Window
{
    private readonly IFinancialService _financial; private readonly AuthenticatedUser _user;
    private readonly string _nicheCode; private readonly TransactionKind _kind;
    private readonly AccountTransactionItem? _editing;
    private readonly OrganizationProfile? _organization=null;
    private readonly ICoreRecordsService? _records;
    private readonly ObservableCollection<CheckVoucherLineEdit> _receiptLines=[];
    private readonly DataGridComboBoxColumn _receiptAccountColumn=new(){Header="Account (type code)",SelectedValuePath="Code",DisplayMemberPath="Display",SelectedValueBinding=new System.Windows.Data.Binding(nameof(CheckVoucherLineEdit.AccountCode)){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},EditingElementStyle=(Style)System.Windows.Application.Current.FindResource("AccountCodeEditingComboBoxStyle"),Width=270};
    private readonly TextBlock _receiptTotal=new(){FontSize=17,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(23,50,77)),HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,5,0,4)};
    private StackPanel? _receiptBreakdownPanel;
    private WrapPanel? _receiptBreakdownActions;
    private bool _itemizedReceipt;
    public bool ProfileChanged { get; private set; }
    public string? SavedReceiptNumber { get; private set; }
    public TransactionEntryWindow(IFinancialService financial, AuthenticatedUser user, string nicheCode, TransactionKind kind,OrganizationProfile? organization=null,ICoreRecordsService? records=null)
    {
        _financial=financial; _user=user; _nicheCode=nicheCode; _kind=kind;_organization=organization;_records=records; InitializeComponent();ConfigureReceiptBreakdown(kind!=TransactionKind.Charge);
        TitleText.Text=kind switch { TransactionKind.Charge=>"Add Charge",TransactionKind.Payment=>"Record Payment or Donation",_=>"Record Donation" };
        NicheText.Text=$"Niche {nicheCode}"; DatePicker.SelectedDate=DateTime.Today;
        EditProfileButton.Visibility=records is null?Visibility.Collapsed:Visibility.Visible;
        StatementButton.Visibility=kind==TransactionKind.Payment&&organization is not null?Visibility.Visible:Visibility.Collapsed;
        ReceiptPanel.Visibility=kind==TransactionKind.Charge?Visibility.Collapsed:Visibility.Visible;
        TrustSplitCheck.Visibility=Visibility.Collapsed;
        Loaded+=async(_,_)=>{var codes=await _financial.GetAccountCodesAsync(kind);AccountCodeCombo.ItemsSource=codes;AccountCodeCombo.SelectedIndex=0;RecoveryAccountCombo.ItemsSource=codes.Where(x=>x.AccountType=="CostRecoverable").ToList();RecoveryAccountCombo.SelectedIndex=0;TrustAccountCombo.ItemsSource=codes.Where(x=>x.AccountType=="TrustFund").ToList();TrustAccountCombo.SelectedIndex=0;if(kind!=TransactionKind.Charge){_receiptAccountColumn.ItemsSource=await _financial.GetAccountCodesAsync(TransactionKind.Payment);AddReceiptLine();AddReceiptLine();AddReceiptLine();ReceiptBox.Text=await _financial.SuggestNextReceiptNumberAsync();}};
    }
    public TransactionEntryWindow(IFinancialService financial,AuthenticatedUser user,string nicheCode,AccountTransactionItem item,OrganizationProfile? organization=null)
    {
        _financial=financial;_user=user;_nicheCode=nicheCode;_kind=item.Kind;_editing=item;_organization=organization;InitializeComponent();ConfigureReceiptBreakdown(item.Kind!=TransactionKind.Charge&&user.Role==UserRole.Administrator);TitleText.Text="Edit Recorded Transaction";SaveButton.Content="Save Changes";NicheText.Text=$"{item.KindLabel} - Niche {nicheCode}";DatePicker.SelectedDate=item.Date.ToDateTime(TimeOnly.MinValue);AmountBox.Text=item.Amount.ToString("N2");ReceiptBox.Text=item.ReceiptNumber??"";DescriptionBox.Text=item.Description??"";ReceiptPanel.Visibility=item.Kind==TransactionKind.Charge?Visibility.Collapsed:Visibility.Visible;PrintReceiptButton.Visibility=item.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance&&organization is not null?Visibility.Visible:Visibility.Collapsed;SavePrintButton.Visibility=item.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance&&organization is not null?Visibility.Visible:Visibility.Collapsed;Loaded+=async(_,_)=>{var codes=await _financial.GetAccountCodesAsync(item.Kind);AccountCodeCombo.ItemsSource=codes;AccountCodeCombo.SelectedItem=codes.FirstOrDefault(x=>x.Code==item.AccountCode);if(_itemizedReceipt){_receiptAccountColumn.ItemsSource=await _financial.GetAccountCodesAsync(TransactionKind.Payment);var lines=await _financial.GetReceiptBreakdownAsync(item.Id);foreach(var line in lines)AddReceiptLine(line);}};
    }
    public TransactionEntryWindow(IFinancialService financial,AuthenticatedUser user,TransactionRegisterItem item,OrganizationProfile? organization=null)
    {
        _financial=financial;_user=user;_nicheCode=item.NicheCode;_kind=item.Kind;_organization=organization;_editing=new AccountTransactionItem(item.Id,item.Date,item.Kind,item.AccountCode,item.AccountName,item.Amount,item.ReceiptNumber,item.Description,null,false,item.RecordedBy,DateTimeOffset.Now);InitializeComponent();ConfigureReceiptBreakdown(item.Kind!=TransactionKind.Charge&&user.Role==UserRole.Administrator);TitleText.Text="Edit Recorded Transaction";SaveButton.Content="Save Changes";NicheText.Text=$"{item.Kind} - Niche {item.NicheCode}";DatePicker.SelectedDate=item.Date.ToDateTime(TimeOnly.MinValue);AmountBox.Text=item.Amount.ToString("N2");ReceiptBox.Text=item.ReceiptNumber??"";DescriptionBox.Text=item.Description??"";ReceiptPanel.Visibility=item.Kind==TransactionKind.Charge?Visibility.Collapsed:Visibility.Visible;PrintReceiptButton.Visibility=item.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance&&organization is not null?Visibility.Visible:Visibility.Collapsed;SavePrintButton.Visibility=item.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance&&organization is not null?Visibility.Visible:Visibility.Collapsed;Loaded+=async(_,_)=>{var codes=await _financial.GetAccountCodesAsync(item.Kind);AccountCodeCombo.ItemsSource=codes;AccountCodeCombo.SelectedItem=codes.FirstOrDefault(x=>x.Code==item.AccountCode);if(_itemizedReceipt){_receiptAccountColumn.ItemsSource=await _financial.GetAccountCodesAsync(TransactionKind.Payment);var lines=await _financial.GetReceiptBreakdownAsync(item.Id);foreach(var line in lines)AddReceiptLine(line);}};
    }
    private async void Save_Click(object sender,RoutedEventArgs e)=>await SaveAsync(false);
    private async void SavePrint_Click(object sender,RoutedEventArgs e)=>await SaveAsync(true);
    private void ConfigureReceiptBreakdown(bool enabled)
    {
        _itemizedReceipt=enabled;if(!enabled)return;StandardAccountPanel.Visibility=Visibility.Collapsed;TrustSplitCheck.Visibility=Visibility.Collapsed;TrustSplitPanel.Visibility=Visibility.Collapsed;
        if(ReceiptPanel.Parent is not StackPanel host)return;
        var grid=new DataGrid{Height=245,AutoGenerateColumns=false,CanUserAddRows=false,ItemsSource=_receiptLines,Margin=new Thickness(0,4,0,4),GridLinesVisibility=DataGridGridLinesVisibility.All};
        grid.Columns.Add(new DataGridTextColumn{Header="In Payment Of / Description",Binding=new System.Windows.Data.Binding(nameof(CheckVoucherLineEdit.Description)){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
        grid.Columns.Add(new DataGridTextColumn{Header="Amount",Binding=new System.Windows.Data.Binding(nameof(CheckVoucherLineEdit.Amount)){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged,StringFormat="N2"},Width=115});grid.Columns.Add(_receiptAccountColumn);
        var add=new Button{Content="Add Breakdown Line",Background=new SolidColorBrush(Color.FromRgb(46,94,135)),Foreground=Brushes.White};add.Click+=(_,_)=>AddReceiptLine();
        var remove=new Button{Content="Remove Selected Line",Margin=new Thickness(8,3,0,3)};remove.Click+=(_,_)=>{if(grid.SelectedItem is CheckVoucherLineEdit line){_receiptLines.Remove(line);UpdateReceiptTotal();}};
        var actions=_receiptBreakdownActions=new WrapPanel();actions.Children.Add(add);actions.Children.Add(remove);
        var block=_receiptBreakdownPanel=new StackPanel{Margin=new Thickness(0,3,0,10)};block.Children.Add(new TextBlock{Text="Receipt Breakdown",FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(23,50,77))});block.Children.Add(new TextBlock{Text="Enter one line for each donation, payment, advance, recovery, or trust-fund allocation included in this receipt.",TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(102,118,132)),Margin=new Thickness(0,2,0,5)});block.Children.Add(grid);block.Children.Add(_receiptTotal);block.Children.Add(actions);
        host.Children.Insert(host.Children.IndexOf(ReceiptPanel),block);DescriptionBox.Visibility=Visibility.Collapsed;var descriptionIndex=host.Children.IndexOf(DescriptionBox);if(descriptionIndex>0)host.Children[descriptionIndex-1].Visibility=Visibility.Collapsed;
    }
    private void RemoveReceiptHint(){if(ReceiptPanel.Children.OfType<DockPanel>().FirstOrDefault() is not DockPanel dock)return;foreach(var hint in dock.Children.OfType<TextBlock>())hint.Visibility=Visibility.Collapsed;}
    private void AddReceiptLine(ReceiptBreakdownLine? source=null){var line=new CheckVoucherLineEdit{AccountCode=source?.AccountCode,Description=source?.Description,Amount=source?.Amount??0};line.PropertyChanged+=(_,_)=>Dispatcher.BeginInvoke(new Action(UpdateReceiptTotal));_receiptLines.Add(line);UpdateReceiptTotal();}
    private void UpdateReceiptTotal()=>_receiptTotal.Text=$"TOTAL RECEIPT: ₱{_receiptLines.Sum(x=>x.Amount):N2}";
    private IReadOnlyList<ReceiptBreakdownLine> CurrentReceiptLines()
    {
        var options=(_receiptAccountColumn.ItemsSource as IEnumerable<AccountCodeOption>)?.ToList()??[];var entered=_receiptLines.Where(x=>x.Amount>0||!string.IsNullOrWhiteSpace(x.AccountCode)||!string.IsNullOrWhiteSpace(x.Description)).ToList();
        if(entered.Count==0)throw new InvalidOperationException("Add at least one receipt breakdown line.");if(entered.Any(x=>x.Amount<=0||string.IsNullOrWhiteSpace(x.AccountCode)||string.IsNullOrWhiteSpace(x.Description)))throw new InvalidOperationException("Complete the description, positive amount, and account for every receipt line.");
        return entered.Select(x=>new ReceiptBreakdownLine(null,x.AccountCode!,options.FirstOrDefault(a=>a.Code==x.AccountCode)?.Name??x.AccountCode!,x.Description!,x.Amount)).ToList();
    }
    private async Task PrintItemizedReceiptAsync(IReadOnlyList<Guid> ids,IReadOnlyList<ReceiptBreakdownLine> lines)
    {
        if(_organization is null)return;var account=await _financial.GetAccountAsync(_nicheCode);var first=account.Transactions.First(x=>ids.Contains(x.Id));var printable=first with{AccountCode=lines.Count>1?"VARIOUS":first.AccountCode,AccountName=lines.Count>1?"Various Accounts":first.AccountName,Amount=lines.Sum(x=>x.Amount),Description=string.Join("; ",lines.Select(x=>$"{x.AccountCode} {x.Description}: {x.Amount:N2}"))};AcknowledgementReceiptPrinter.Print(printable,_nicheCode,account.CustomerName,_organization);
    }
    private async Task SaveAsync(bool printAfterSave)
    {
        try
        {
            var date=DatePicker.SelectedDate is {} d?DateOnly.FromDateTime(d):throw new InvalidOperationException("Transaction date is required.");
            if(_itemizedReceipt)
            {
                var lines=CurrentReceiptLines();IReadOnlyList<Guid> ids=_editing is null
                    ?await _financial.PostItemizedReceiptAsync(_nicheCode,date,ReceiptBox.Text,lines,_user)
                    :await _financial.UpdateItemizedReceiptAsync(_editing.Id,date,ReceiptBox.Text,lines,_user);
                if(printAfterSave)await PrintItemizedReceiptAsync(ids,lines);SavedReceiptNumber=ReceiptBox.Text.Trim();DialogResult=true;return;
            }
            if(_editing is null&&TrustSplitCheck.IsChecked==true)
            {
                if(RecoveryAccountCombo.SelectedItem is not AccountCodeOption recoveryCode||TrustAccountCombo.SelectedItem is not AccountCodeOption trustCode)throw new InvalidOperationException("Select both the cost-recovery and trust-fund accounts.");
                if(!decimal.TryParse(RecoveryAmountBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var recovery)||!decimal.TryParse(TrustAmountBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var trust))throw new InvalidOperationException("Enter valid amounts for cost recovery and trust fund.");
                var id=await _financial.PostTrustFundReceiptAsync(new(_nicheCode,date,recoveryCode.Code,recovery,trustCode.Code,trust,ReceiptBox.Text,DescriptionBox.Text),_user);
                if(printAfterSave&&_organization is not null){var account=await _financial.GetAccountAsync(_nicheCode);var item=account.Transactions.Single(x=>x.Id==id);AcknowledgementReceiptPrinter.Print(item,_nicheCode,account.CustomerName,_organization);}SavedReceiptNumber=ReceiptBox.Text.Trim();DialogResult=true;return;
            }
            if(AccountCodeCombo.SelectedItem is not AccountCodeOption code)throw new InvalidOperationException("Select an account code.");
            if(!decimal.TryParse(AmountBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var amount))throw new InvalidOperationException("Enter a valid amount.");
            if(_editing is not null){await _financial.UpdateTransactionAsync(new(_editing.Id,date,code.Code,amount,ReceiptBox.Text,DescriptionBox.Text),_user);if(printAfterSave&&_organization is not null){var account=await _financial.GetAccountAsync(_nicheCode);var item=account.Transactions.Single(x=>x.Id==_editing.Id);AcknowledgementReceiptPrinter.Print(item,_nicheCode,account.CustomerName,_organization);}}
            else{var postedKind=_kind==TransactionKind.Payment?code.AccountType switch{"Donation"=>TransactionKind.Donation,"CustomerAdvance"=>TransactionKind.CustomerAdvance,_=>TransactionKind.Payment}:_kind;if(printAfterSave&&postedKind==TransactionKind.Charge)throw new InvalidOperationException("Charges do not produce an acknowledgment receipt.");var id=await _financial.PostAsync(new PostAccountTransactionRequest(_nicheCode,postedKind,date,code.Code,amount,ReceiptBox.Text,DescriptionBox.Text),_user);if(printAfterSave&&_organization is not null){var account=await _financial.GetAccountAsync(_nicheCode);var item=account.Transactions.Single(x=>x.Id==id);AcknowledgementReceiptPrinter.Print(item,_nicheCode,account.CustomerName,_organization);}}
            SavedReceiptNumber=_kind==TransactionKind.Charge?null:ReceiptBox.Text.Trim();DialogResult=true;
        }catch(Exception ex){MessageBox.Show(ex.Message,"Unable to save transaction",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void Cancel_Click(object sender,RoutedEventArgs e)=>Close();
    private void Statement_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(_organization is null)throw new InvalidOperationException("Organization information is unavailable.");
            new TransactionHistoryWindow(_financial,_user,_nicheCode,_organization){Owner=this}.ShowDialog();
        }catch(Exception ex){MessageBox.Show(ex.Message,"Statement of Account",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private async void EditProfile_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(_records is null)return;var profile=await _records.GetNicheProfileAsync(_nicheCode);
            if(profile.CustomerId is null)throw new InvalidOperationException("No donor is assigned to this niche.");
            if(new CustomerEditWindow(_records,_user,profile){Owner=this}.ShowDialog()==true){ProfileChanged=true;profile=await _records.GetNicheProfileAsync(_nicheCode);NicheText.Text=$"Niche {_nicheCode} — {profile.CustomerName}";}
        }catch(Exception ex){MessageBox.Show(ex.Message,"Edit donor profile",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void AccountCodeCombo_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(_editing is null)SavePrintButton.Visibility=_kind!=TransactionKind.Charge&&AccountCodeCombo.SelectedItem is AccountCodeOption&&_organization is not null?Visibility.Visible:Visibility.Collapsed;}
    private void TrustSplitChanged(object sender,RoutedEventArgs e){var split=TrustSplitCheck.IsChecked==true;TrustSplitPanel.Visibility=split?Visibility.Visible:Visibility.Collapsed;StandardAccountPanel.Visibility=split?Visibility.Collapsed:Visibility.Visible;SavePrintButton.Visibility=_organization is not null?Visibility.Visible:Visibility.Collapsed;}
    private void SplitAmountChanged(object sender,System.Windows.Controls.TextChangedEventArgs e){decimal.TryParse(RecoveryAmountBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var recovery);decimal.TryParse(TrustAmountBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var trust);SplitTotalText.Text=$"Total receipt: {recovery+trust:₱#,##0.00}";}
    private async void PrintReceipt_Click(object sender,RoutedEventArgs e){try{if(_editing is null||_editing.Kind is not (TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance)||_organization is null)throw new InvalidOperationException("Only a saved payment, donation, or customer advance receipt can be printed here.");var lines=await _financial.GetReceiptBreakdownAsync(_editing.Id);if(lines.Count>1){await PrintItemizedReceiptAsync(lines.Where(x=>x.TransactionId is not null).Select(x=>x.TransactionId!.Value).ToList(),lines);return;}var account=await _financial.GetAccountAsync(_nicheCode);var item=account.Transactions.Single(x=>x.Id==_editing.Id);if(item.IsReversed)throw new InvalidOperationException("A reversed transaction cannot be printed as an active receipt.");AcknowledgementReceiptPrinter.Print(item,_nicheCode,account.CustomerName,_organization);}catch(Exception ex){MessageBox.Show(ex.Message,"Print acknowledgment receipt",MessageBoxButton.OK,MessageBoxImage.Warning);}}
}
