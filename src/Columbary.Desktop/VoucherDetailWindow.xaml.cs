using System.Windows;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class VoucherDetailWindow : Window
{
    private readonly IVoucherService _service;
    private readonly AuthenticatedUser _user;
    private readonly OrganizationProfile? _organization;
    private readonly DepositEntry? _deposit;
    private readonly CashVoucherEntry? _cash;

    public VoucherDetailWindow(IVoucherService service, AuthenticatedUser user, DepositEntry x, OrganizationProfile? organization)
    {
        _service=service;_user=user;_deposit=x;_organization=organization;InitializeComponent();
        EditButton.Visibility=user.Role==UserRole.Administrator?Visibility.Visible:Visibility.Collapsed;
        TitleText.Text="Deposit Voucher";NumberText.Text=$"Document No. {x.DocumentNumber}";
        DetailsText.Text=$"Date: {x.Date:MMMM d, yyyy}\nDeposit type: {x.DepositType}\nDestination / Bank: {x.Destination}\nProof reference: {x.ProofReference??"-"}\nDebit: {x.DebitAccount}\nCredit: {x.CreditAccount}\nAmount: {x.AmountDisplay}\nRemarks: {x.Remarks??"-"}\nPrepared by: {x.RecordedBy}";
    }

    public VoucherDetailWindow(IVoucherService service, AuthenticatedUser user, CashVoucherEntry x, OrganizationProfile? organization)
    {
        _service=service;_user=user;_cash=x;_organization=organization;InitializeComponent();
        EditButton.Visibility=user.Role==UserRole.Administrator?Visibility.Visible:Visibility.Collapsed;
        TitleText.Text="Check Voucher";NumberText.Text=$"Document No. {x.DocumentNumber}";
        DetailsText.Text=$"Date: {x.Date:MMMM d, yyyy}\nPayee: {x.Payee.ToUpperInvariant()}\nAccount debit: {x.AccountCode} - {x.AccountName}\n{(x.DeductionAmount>0?$"Employee dues credit: {x.DeductionAccountCode} - {x.DeductionAccountName}: {x.DeductionDisplay}\n":"")}{(x.SssDeduction>0?$"SSS payable credit: 2110 - {x.SssDeduction:₱#,##0.00}\n":"")}{(x.PhilHealthDeduction>0?$"PhilHealth payable credit: 2120 - {x.PhilHealthDeduction:₱#,##0.00}\n":"")}{(x.PagIbigDeduction>0?$"Pag-IBIG payable credit: 2130 - {x.PagIbigDeduction:₱#,##0.00}\n":"")}Cash in Bank credit: 1020 - Cash in Bank: {x.NetAmountDisplay}\nParticulars: {x.Particulars}\nCheck number: {x.CheckNumber??"-"}\nBank account: {x.BankAccount??"-"}\nGross amount: {x.AmountDisplay}\nTotal deductions: {x.TotalDeductions:₱#,##0.00}\nNet check: {x.NetAmountDisplay}\nPrepared by: {x.RecordedBy}";
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        var editor=_deposit is not null
            ? new VoucherEditWindow(_service,_user,_deposit,_organization)
            : new VoucherEditWindow(_service,_user,_cash!,_organization);
        editor.Owner=this;
        if(editor.ShowDialog()==true)DialogResult=true;
    }
    private void Close_Click(object sender,RoutedEventArgs e)=>Close();
}
