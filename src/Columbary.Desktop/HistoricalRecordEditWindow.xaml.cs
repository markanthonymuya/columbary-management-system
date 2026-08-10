using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class HistoricalRecordEditWindow : Window
{
    private readonly IHistoricalRecordsService _service;
    private readonly IAccountingService _accounting;
    private readonly ICoreRecordsService _records;
    private readonly AuthenticatedUser _user;
    private readonly HistoricalRecordEntry? _existing;
    private readonly ObservableCollection<LineEdit> _lines=[];
    private readonly List<DonorChoice> _donors=[];
    private DonorChoice? _selectedDonor;
    private bool _selectingDonor;
    public HistoricalRecordEditWindow(IHistoricalRecordsService service,IAccountingService accounting,ICoreRecordsService records,AuthenticatedUser user,DateOnly initialDate,HistoricalRecordEntry? existing=null)
    {
        _service=service;_accounting=accounting;_records=records;_user=user;_existing=existing;InitializeComponent();
        TypeCombo.ItemsSource=Enum.GetValues<HistoricalDocumentType>();
        StatusCombo.ItemsSource=new[]{"Draft","For Verification","Verified","Excluded"};
        LinesGrid.ItemsSource=_lines;DatePicker.SelectedDate=initialDate.ToDateTime(TimeOnly.MinValue);
        Loaded+=LoadAsync;PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape)Close();};
    }
    private async void LoadAsync(object sender,RoutedEventArgs e)
    {
        var accounts=await _accounting.GetAccountsAsync();AccountColumn.ItemsSource=accounts.Select(x=>new AccountChoice(x.Code,$"{x.Code} — {x.Name}")).ToList();
        foreach(var donor in (await _records.SearchCustomersAsync("")).Where(x=>!string.IsNullOrWhiteSpace(x.NicheCode)))
        {
            var profile=await _records.GetNicheProfileAsync(donor.NicheCode!);
            _donors.Add(new(donor.NicheCode!,donor.FullName,$"{NicheCode.Describe(donor.NicheCode!)} — {profile.BlockName} — {donor.FullName}"));
        }
        if(_existing is null){TypeCombo.SelectedItem=HistoricalDocumentType.Receipt;StatusCombo.SelectedItem="For Verification";ResetLines();ApplyDocumentType();return;}
        TypeCombo.SelectedItem=_existing.DocumentType;NumberBox.Text=_existing.DocumentNumber;DatePicker.SelectedDate=_existing.TransactionDate.ToDateTime(TimeOnly.MinValue);
        PartyBox.Text=_existing.Party;ParticularsBox.Text=_existing.Particulars;
        if(!string.IsNullOrWhiteSpace(_existing.NicheCode)&&_donors.FirstOrDefault(x=>x.NicheCode.Equals(_existing.NicheCode,StringComparison.OrdinalIgnoreCase)) is{} donorChoice)SelectDonor(donorChoice);
        PaymentMethodBox.Text=_existing.PaymentMethod;
        CheckNumberBox.Text=_existing.CheckNumber;BankBox.Text=_existing.BankName;SourceBox.Text=_existing.SourceReference;StatusCombo.SelectedItem=_existing.VerificationStatus;NotesBox.Text=_existing.Notes;
        foreach(var x in _existing.Lines)_lines.Add(new(){AccountCode=x.AccountCode,Description=x.Description,Amount=x.Amount});
        NextButton.Visibility=Visibility.Collapsed;ApplyDocumentType();
        if(_existing.VerificationStatus=="Verified"&&_user.Role!=Columbary.Domain.UserRole.Administrator)
        {foreach(var c in new Control[]{TypeCombo,NumberBox,DatePicker,PartyBox,DonorSearchBox,PaymentMethodBox,CheckNumberBox,BankBox,SourceBox,ParticularsBox,StatusCombo,NotesBox,LinesGrid})c.IsEnabled=false;}
    }
    private void AddLine_Click(object sender,RoutedEventArgs e)=>_lines.Add(new());
    private async void Save_Click(object sender,RoutedEventArgs e)=>await SaveAsync(false);
    private async void Next_Click(object sender,RoutedEventArgs e)=>await SaveAsync(true);
    private async Task SaveAsync(bool moveNext)
    {
        try
        {
            if(DatePicker.SelectedDate is not DateTime date)throw new InvalidOperationException("Select the original transaction date.");
            var request=new SaveHistoricalRecordRequest(_existing?.Id,(HistoricalDocumentType)TypeCombo.SelectedItem!,NumberBox.Text,
                DateOnly.FromDateTime(date),PartyBox.Text,ParticularsBox.Text,SelectedNicheCode(),PaymentMethodBox.Text,CheckNumberBox.Text,
                BankBox.Text,SourceBox.Text,(string)StatusCombo.SelectedItem!,NotesBox.Text,
                _lines.Where(x=>x.Amount>0).Select(x=>new HistoricalRecordLine(x.AccountCode??"","",x.Description??"",x.Amount)).ToList());
            await _service.SaveAsync(request,_user);
            if(!moveNext){DialogResult=true;return;}
            var next=SuggestNextNumber(NumberBox.Text);
            NumberBox.Text=next;PartyBox.Clear();ClearDonor();PaymentMethodBox.Clear();
            CheckNumberBox.Clear();BankBox.Clear();SourceBox.Clear();ParticularsBox.Clear();NotesBox.Clear();ResetLines();
            NumberBox.Focus();NumberBox.SelectAll();
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Unable to save historical record",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private void Close_Click(object sender,RoutedEventArgs e)=>Close();
    private string? SelectedNicheCode()
    {
        var text=DonorSearchBox.Text?.Trim();if(string.IsNullOrWhiteSpace(text))return null;
        if(_selectedDonor is not null)return _selectedDonor.NicheCode;
        var match=_donors.FirstOrDefault(x=>x.NicheCode.Equals(text,StringComparison.OrdinalIgnoreCase)||x.DonorName.Equals(text,StringComparison.OrdinalIgnoreCase)||x.Display.Equals(text,StringComparison.OrdinalIgnoreCase));
        if(match is null)throw new InvalidOperationException("Select the intended donor from the suggestions, or clear the optional donor link.");
        return match.NicheCode;
    }
    private void DonorSearchBox_TextChanged(object sender,TextChangedEventArgs e)
    {
        if(_selectingDonor)return;
        _selectedDonor=null;MatchedDonorText.Text="";
        var typed=DonorSearchBox.Text.Trim();
        if(typed.Length==0){DonorSuggestionsPopup.IsOpen=false;DonorSuggestionsList.ItemsSource=null;return;}
        var terms=typed.Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var matches=_donors.Where(x=>terms.All(term=>x.SearchText.Contains(term,StringComparison.OrdinalIgnoreCase))).Take(20).ToList();
        DonorSuggestionsList.ItemsSource=matches;DonorSuggestionsList.SelectedIndex=-1;DonorSuggestionsPopup.IsOpen=matches.Count>0;
    }
    private void DonorSearchBox_KeyDown(object sender,KeyEventArgs e)
    {
        if(!DonorSuggestionsPopup.IsOpen)return;
        if(e.Key==Key.Down){DonorSuggestionsList.SelectedIndex=Math.Min(DonorSuggestionsList.Items.Count-1,DonorSuggestionsList.SelectedIndex+1);DonorSuggestionsList.ScrollIntoView(DonorSuggestionsList.SelectedItem);e.Handled=true;}
        else if(e.Key==Key.Up){DonorSuggestionsList.SelectedIndex=Math.Max(0,DonorSuggestionsList.SelectedIndex-1);DonorSuggestionsList.ScrollIntoView(DonorSuggestionsList.SelectedItem);e.Handled=true;}
        else if(e.Key==Key.Enter&&DonorSuggestionsList.SelectedItem is DonorChoice choice){SelectDonor(choice);e.Handled=true;}
        else if(e.Key==Key.Escape){DonorSuggestionsPopup.IsOpen=false;e.Handled=true;}
    }
    private void DonorSuggestion_Click(object sender,MouseButtonEventArgs e){if(DonorSuggestionsList.SelectedItem is DonorChoice choice)SelectDonor(choice);}
    private void SelectDonor(DonorChoice choice)
    {
        _selectedDonor=choice;DonorSuggestionsPopup.IsOpen=false;_selectingDonor=true;
        DonorSearchBox.Text=choice.DonorName;DonorSearchBox.CaretIndex=DonorSearchBox.Text.Length;_selectingDonor=false;
        MatchedDonorText.Text=$"Selected: {choice.Display}";
        if(string.IsNullOrWhiteSpace(PartyBox.Text))PartyBox.Text=choice.DonorName;
    }
    private void ClearDonor(){_selectedDonor=null;_selectingDonor=true;DonorSearchBox.Clear();_selectingDonor=false;MatchedDonorText.Text="";DonorSuggestionsPopup.IsOpen=false;}
    private void TypeCombo_SelectionChanged(object sender,SelectionChangedEventArgs e)=>ApplyDocumentType();
    private void ApplyDocumentType()
    {
        if(TypeCombo.SelectedItem is not HistoricalDocumentType type)return;
        DonorLinkPanel.Visibility=type==HistoricalDocumentType.Receipt?Visibility.Visible:Visibility.Collapsed;
        PaymentMethodPanel.Visibility=type==HistoricalDocumentType.Receipt?Visibility.Visible:Visibility.Collapsed;
        CheckBankPanel.Visibility=type is HistoricalDocumentType.Receipt or HistoricalDocumentType.CheckVoucher?Visibility.Visible:Visibility.Collapsed;
        PartyPanel.Visibility=type==HistoricalDocumentType.JournalReference?Visibility.Collapsed:Visibility.Visible;
        PartyLabel.Text=type switch{HistoricalDocumentType.Receipt=>"Received from / donor",HistoricalDocumentType.CheckVoucher=>"Payee",HistoricalDocumentType.DepositVoucher=>"Bank / depository",HistoricalDocumentType.PettyCashVoucher=>"Payee",_=>"Party"};
        if(type==HistoricalDocumentType.JournalReference&&string.IsNullOrWhiteSpace(PartyBox.Text))PartyBox.Text="Journal Reference";
    }
    private void ResetLines(){_lines.Clear();for(var i=0;i<3;i++)_lines.Add(new());}
    private static string SuggestNextNumber(string value)
    {
        var match=System.Text.RegularExpressions.Regex.Match(value??"",@"^(.*?)(\d+)$");
        if(!match.Success)return "";
        var digits=match.Groups[2].Value;return match.Groups[1].Value+(long.Parse(digits)+1).ToString(new string('0',digits.Length));
    }
    private sealed record AccountChoice(string Code,string Display);
    private sealed record DonorChoice(string NicheCode,string DonorName,string Display){public string SearchText=>$"{DonorName} {NicheCode} {Display}";}
    private sealed class LineEdit { public string? AccountCode{get;set;} public string? Description{get;set;} public decimal Amount{get;set;} }
}
