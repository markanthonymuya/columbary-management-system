using System.Windows;
using Columbary.Application;
namespace Columbary.Desktop;
public partial class PasswordChangeWindow : Window
{private readonly IUserAccountService _accounts;private readonly Guid _userId;public PasswordChangeWindow(IUserAccountService accounts,Guid userId){_accounts=accounts;_userId=userId;InitializeComponent();}private async void Save_Click(object sender,RoutedEventArgs e){try{if(NewPasswordBox.Password!=ConfirmPasswordBox.Password)throw new InvalidOperationException("The passwords do not match.");await _accounts.ChangeOwnPasswordAsync(_userId,NewPasswordBox.Password);DialogResult=true;}catch(Exception ex){ErrorText.Text=ex.Message;}}}
