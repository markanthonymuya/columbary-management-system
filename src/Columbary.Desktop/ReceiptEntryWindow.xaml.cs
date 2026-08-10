using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class ReceiptEntryWindow:Window
{
    private readonly IFinancialService _financial;
    private readonly ICoreRecordsService _records;
    private readonly AuthenticatedUser _user;
    private readonly OrganizationProfile _organization;
    private readonly ObservableCollection<CheckVoucherLineEdit> _lines=[];
    private IReadOnlyList<CustomerListItem> _matches=[];
    private CustomerListItem? _selectedDonor;
    private int _searchVersion;
    private bool _selectingDonor;
    public bool HasChanges{get;private set;}

    public ReceiptEntryWindow(IFinancialService financial,ICoreRecordsService records,AuthenticatedUser user,OrganizationProfile organization)
    {
        _financial=financial;_records=records;_user=user;_organization=organization;
        InitializeComponent();BreakdownGrid.ItemsSource=_lines;DateBox.SelectedDate=DateTime.Today;
        Loaded+=LoadAsync;
    }

    private async void LoadAsync(object sender,RoutedEventArgs e)
    {
        try
        {
            AccountColumn.ItemsSource=await _financial.GetAccountCodesAsync(TransactionKind.Payment);
            ReceiptBox.Text=await _financial.SuggestNextReceiptNumberAsync();
            AddBlankLines(3);DonorSearchBox.Focus();
        }
        catch(Exception ex){Error(ex);}
    }

    private async void DonorSearchBox_TextChanged(object sender,TextChangedEventArgs e)
    {
        if(_selectingDonor)return;
        var text=DonorSearchBox.Text.Trim();_selectedDonor=null;MatchedDonorText.Text="";
        if(text.Length<1){DonorSuggestionsPopup.IsOpen=false;DonorSuggestionsList.ItemsSource=null;return;}
        var version=++_searchVersion;
        try
        {
            var typed=text;var matches=(await _records.SearchCustomersAsync(typed)).Where(x=>!string.IsNullOrWhiteSpace(x.NicheCode)).Take(20).ToList();
            if(version!=_searchVersion||!string.Equals(DonorSearchBox.Text.Trim(),typed,StringComparison.Ordinal))return;
            _matches=matches;DonorSuggestionsList.ItemsSource=_matches.Select(x=>new DonorChoice(x,$"{x.FullName} — {x.NicheCode}")).ToList();
            DonorSuggestionsList.SelectedIndex=-1;DonorSuggestionsPopup.IsOpen=_matches.Count>0;
        }
        catch(Exception ex){Error(ex);}
    }

    private void DonorSearchBox_KeyDown(object sender,KeyEventArgs e)
    {
        if(!DonorSuggestionsPopup.IsOpen)return;
        if(e.Key==Key.Down){DonorSuggestionsList.SelectedIndex=Math.Min(DonorSuggestionsList.Items.Count-1,DonorSuggestionsList.SelectedIndex+1);DonorSuggestionsList.ScrollIntoView(DonorSuggestionsList.SelectedItem);e.Handled=true;}
        else if(e.Key==Key.Up){DonorSuggestionsList.SelectedIndex=Math.Max(0,DonorSuggestionsList.SelectedIndex-1);DonorSuggestionsList.ScrollIntoView(DonorSuggestionsList.SelectedItem);e.Handled=true;}
        else if(e.Key==Key.Enter&&DonorSuggestionsList.SelectedItem is DonorChoice choice){SelectDonor(choice);e.Handled=true;}
    }

    private void DonorSuggestion_Click(object sender,MouseButtonEventArgs e){if(DonorSuggestionsList.SelectedItem is DonorChoice choice)SelectDonor(choice);}
    private void SelectDonor(DonorChoice choice)
    {
        _selectedDonor=choice.Customer;DonorSuggestionsPopup.IsOpen=false;
        _selectingDonor=true;DonorSearchBox.Text=choice.Customer.FullName;DonorSearchBox.CaretIndex=DonorSearchBox.Text.Length;_selectingDonor=false;
        MatchedDonorText.Text=$"Selected: {choice.Customer.FullName} — niche {choice.Customer.NicheCode}";
    }

    private async Task<CustomerListItem> ResolveDonorAsync()
    {
        if(_selectedDonor is not null)return _selectedDonor;
        var text=DonorSearchBox.Text.Trim();
        var matches=(await _records.SearchCustomersAsync(text)).Where(x=>!string.IsNullOrWhiteSpace(x.NicheCode)).ToList();
        var exact=matches.FirstOrDefault(x=>string.Equals(x.NicheCode,text,StringComparison.OrdinalIgnoreCase))
                  ??matches.FirstOrDefault(x=>string.Equals(x.FullName,text,StringComparison.OrdinalIgnoreCase));
        if(exact is null)throw new InvalidOperationException(matches.Count>1
            ?"Select the correct donor from the matching list before saving."
            :"No assigned donor was found for that name or niche code.");
        _selectedDonor=exact;return exact;
    }

    private IReadOnlyList<ReceiptBreakdownLine> CurrentLines()
    {
        var options=(AccountColumn.ItemsSource as IEnumerable<AccountCodeOption>)?.ToList()??[];
        var entered=_lines.Where(x=>x.Amount>0||!string.IsNullOrWhiteSpace(x.AccountCode)||!string.IsNullOrWhiteSpace(x.Description)).ToList();
        if(entered.Count==0)throw new InvalidOperationException("Enter at least one receipt breakdown line.");
        if(entered.Any(x=>x.Amount<=0||string.IsNullOrWhiteSpace(x.AccountCode)||string.IsNullOrWhiteSpace(x.Description)))
            throw new InvalidOperationException("Complete the description, account code, and positive amount for every used line.");
        return entered.Select(x=>new ReceiptBreakdownLine(null,x.AccountCode!,
            options.FirstOrDefault(a=>a.Code==x.AccountCode)?.Name??x.AccountCode!,x.Description!,x.Amount)).ToList();
    }

    private async Task<bool> SaveCurrentAsync(bool print,bool continueEntry)
    {
        try
        {
            if(DateBox.SelectedDate is not{} date)throw new InvalidOperationException("Transaction date is required.");
            if(string.IsNullOrWhiteSpace(ReceiptBox.Text))throw new InvalidOperationException("The physical AR number is required.");
            var donor=await ResolveDonorAsync();var lines=CurrentLines();
            var ids=await _financial.PostItemizedReceiptAsync(donor.NicheCode!,DateOnly.FromDateTime(date),ReceiptBox.Text,lines,_user);
            HasChanges=true;AccountingDataChanged.Notify();
            if(print)
            {
                var account=await _financial.GetAccountAsync(donor.NicheCode!);
                var first=account.Transactions.First(x=>ids.Contains(x.Id));
                var printable=first with{AccountCode=lines.Count>1?"VARIOUS":first.AccountCode,
                    AccountName=lines.Count>1?"Various Accounts":first.AccountName,Amount=lines.Sum(x=>x.Amount),
                    Description=string.Join("; ",lines.Select(x=>$"{x.AccountCode} {x.Description}: {x.Amount:N2}"))};
                AcknowledgementReceiptPrinter.Print(printable,donor.NicheCode!,account.CustomerName,_organization);
            }
            if(continueEntry){await ResetForNextAsync();return true;}
            DialogResult=true;return true;
        }
        catch(Exception ex){Error(ex);return false;}
    }

    private async Task ResetForNextAsync()
    {
        DonorSuggestionsPopup.IsOpen=false;DonorSuggestionsList.ItemsSource=null;DonorSearchBox.Clear();_selectedDonor=null;_matches=[];MatchedDonorText.Text="";
        _lines.Clear();AddBlankLines(3);ReceiptBox.Text=await _financial.SuggestNextReceiptNumberAsync();
        DateBox.SelectedDate=DateTime.Today;DonorSearchBox.Focus();
    }

    private async void Next_Click(object sender,RoutedEventArgs e)=>await SaveCurrentAsync(false,true);
    private async void Save_Click(object sender,RoutedEventArgs e)=>await SaveCurrentAsync(false,false);
    private async void SavePrint_Click(object sender,RoutedEventArgs e)=>await SaveCurrentAsync(true,false);
    private void AddLine_Click(object sender,RoutedEventArgs e)=>AddBlankLines(1);
    private void RemoveLine_Click(object sender,RoutedEventArgs e){if(BreakdownGrid.SelectedItem is CheckVoucherLineEdit line&&_lines.Count>1)_lines.Remove(line);UpdateTotal();}
    private void AddBlankLines(int count){for(var i=0;i<count;i++){var line=new CheckVoucherLineEdit();line.PropertyChanged+=(_,_)=>Dispatcher.BeginInvoke(new Action(UpdateTotal));_lines.Add(line);}UpdateTotal();}
    private void UpdateTotal(){try{TotalText.Text=$"TOTAL RECEIPT: ₱{_lines.Sum(x=>x.Amount):N2}";}catch{TotalText.Text="TOTAL RECEIPT: ₱0.00";}}
    private void Error(Exception ex)=>MessageBox.Show(ex.Message,"Record Donation / Payment",MessageBoxButton.OK,MessageBoxImage.Warning);
    private sealed record DonorChoice(CustomerListItem Customer,string Display);
}
