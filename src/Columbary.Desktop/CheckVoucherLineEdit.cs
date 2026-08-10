using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Columbary.Desktop;

public sealed class CheckVoucherLineEdit:INotifyPropertyChanged
{
    private string? _accountCode;
    private string? _accountName;
    private string? _description;
    private decimal _amount;

    public string? AccountCode { get=>_accountCode;set{if(_accountCode==value)return;_accountCode=value;Changed();} }
    public string? AccountName { get=>_accountName;set{if(_accountName==value)return;_accountName=value;Changed();} }
    public string? Description { get=>_description;set{if(_description==value)return;_description=value;Changed();} }
    public decimal Amount { get=>_amount;set{if(_amount==value)return;_amount=value;Changed();} }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName]string? name=null)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
}
