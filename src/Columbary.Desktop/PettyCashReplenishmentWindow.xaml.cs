using System.Globalization;
using System.Windows;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class PettyCashReplenishmentWindow:Window
{
    private readonly IVoucherService _service;
    private readonly AuthenticatedUser _user;
    private readonly OrganizationProfile _organization;
    private readonly IReadOnlyList<PettyCashVoucherEntry> _pcvs;

    public PettyCashReplenishmentWindow(IVoucherService service,AuthenticatedUser user,OrganizationProfile organization,DateOnly begin,DateOnly end,decimal amount,string description,IReadOnlyList<PettyCashVoucherEntry> pcvs)
    {
        _service=service;_user=user;_organization=organization;_pcvs=pcvs;
        InitializeComponent();
        PeriodText.Text=$"Unreplenished PCVs from {begin:MMMM d, yyyy} to {end:MMMM d, yyyy}.";
        var groups=pcvs.GroupBy(x=>new{x.AccountCode,x.AccountName}).OrderBy(x=>x.Key.AccountCode)
            .Select(x=>$"{x.Key.AccountCode} - {x.Key.AccountName}: ₱{x.Sum(v=>v.Amount):N2}");
        CalculationText.Text=$"{pcvs.Count} unreplenished voucher(s)\nRecommended replenishment: ₱{amount:N2}\n\nEXPENSE ITEMIZATION\n{string.Join("\n",groups)}";
        DateBox.SelectedDate=DateTime.Today;
        PayeeBox.Text=$"Petty Cash Custodian c/o {user.DisplayName}";
        DescriptionBox.Text=description;AmountBox.Text=amount.ToString("N2");
        Loaded+=async(_,_)=>NumberBox.Text=await _service.SuggestDocumentNumberAsync(true);
    }

    private async void Save_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(DateBox.SelectedDate is not{} date)throw new InvalidOperationException("Voucher date is required.");
            if(!decimal.TryParse(AmountBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var amount))throw new InvalidOperationException("Enter a valid amount.");
            if(string.IsNullOrWhiteSpace(DescriptionBox.Text))throw new InvalidOperationException("Description is required.");
            var particulars=DescriptionBox.Text.Trim();
            var number=await _service.SaveCashVoucherAsync(NumberBox.Text,DateOnly.FromDateTime(date),PayeeBox.Text,"1010",particulars,CheckBox.Text,BankBox.Text,amount,_user);
            await _service.MarkPettyCashReplenishedAsync(_pcvs.Select(x=>x.Id).ToList(),number,_user);
            if(sender is FrameworkElement{Tag:"print"})
            {
                var lines=_pcvs.SelectMany(x=>x.ExpenseLines is{Count:>0}
                    ?x.ExpenseLines.Select(line=>line with{Description=$"{x.DocumentNumber} - {line.Description}"})
                    :[new CheckVoucherExpenseLine(x.AccountCode,x.AccountName,$"{x.DocumentNumber} - {x.Particulars}",x.Amount)]).ToList();
                var voucher=new CashVoucherEntry(Guid.Empty,number,DateOnly.FromDateTime(date),PayeeBox.Text,"1010","Petty Cash",particulars,CheckBox.Text,BankBox.Text,amount,_user.DisplayName,ExpenseLines:lines);
                if(!CashVoucherDesignerPrinter.Preview(voucher,_organization,this))
                    new PrintPreviewWindow(CashVoucherDocument.Create(voucher,_organization),$"Check Voucher {number}"){Owner=this}.ShowDialog();
            }
            DialogResult=true;
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Petty Cash Replenishment",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
}
