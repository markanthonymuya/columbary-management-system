using System.Windows;
using System.Windows.Controls;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class UserManagementWindow:Window
{
 private readonly IUserAccountService _accounts;private readonly AuthenticatedUser _actor;private UserAccountItem? _selected;
 private readonly CheckBox _editTransactionsCheck=new(){Content="Allow transaction editing",IsChecked=true,Margin=new Thickness(0,0,0,10),ToolTip="Administrator-controlled permission for Secretary corrections."};
 public UserManagementWindow(IUserAccountService accounts,AuthenticatedUser actor){_accounts=accounts;_actor=actor;InitializeComponent();if(ActiveCheck.Parent is StackPanel panel)panel.Children.Insert(panel.Children.IndexOf(ActiveCheck)+1,_editTransactionsCheck);RoleCombo.ItemsSource=Enum.GetValues<UserRole>();RoleCombo.SelectedItem=UserRole.Secretary;Loaded+=async(_,_)=>await RefreshAsync();}
 private async Task RefreshAsync()=>UserGrid.ItemsSource=await _accounts.GetUsersAsync(_actor);
 private void UserGrid_SelectionChanged(object sender,SelectionChangedEventArgs e){if(UserGrid.SelectedItem is not UserAccountItem item)return;_selected=item;FormTitle.Text="Edit User";UsernameBox.Text=item.Username;UsernameBox.IsEnabled=false;DisplayNameBox.Text=item.DisplayName;EmailBox.Text=item.Email.EndsWith("@local")?"":item.Email;RoleCombo.SelectedItem=item.Role;ActiveCheck.IsChecked=item.IsActive;_editTransactionsCheck.IsChecked=item.CanEditTransactions;PasswordBox.Clear();SaveButton.Content="Save Changes";ResetButton.IsEnabled=true;ErrorText.Text="";}
 private async void Save_Click(object sender,RoutedEventArgs e){try{ErrorText.Text="";var canEdit=_editTransactionsCheck.IsChecked==true;if(_selected is null)await _accounts.CreateUserAsync(UsernameBox.Text,DisplayNameBox.Text,EmailBox.Text,(UserRole)RoleCombo.SelectedItem!,canEdit,PasswordBox.Password,_actor);else await _accounts.UpdateUserAsync(_selected.Id,DisplayNameBox.Text,EmailBox.Text,(UserRole)RoleCombo.SelectedItem!,ActiveCheck.IsChecked==true,canEdit,_actor);await RefreshAsync();Clear();}catch(Exception ex){ErrorText.Text=ex.Message;}}
 private async void Reset_Click(object sender,RoutedEventArgs e){try{if(_selected is null)return;await _accounts.ResetPasswordAsync(_selected.Id,PasswordBox.Password,_actor);MessageBox.Show("Temporary password saved. The user must change it at next sign-in.","Password Reset");PasswordBox.Clear();await RefreshAsync();}catch(Exception ex){ErrorText.Text=ex.Message;}}
 private void Clear_Click(object sender,RoutedEventArgs e)=>Clear();
 private void Clear(){_selected=null;UserGrid.SelectedItem=null;FormTitle.Text="Create User";UsernameBox.IsEnabled=true;UsernameBox.Clear();DisplayNameBox.Clear();EmailBox.Clear();PasswordBox.Clear();RoleCombo.SelectedItem=UserRole.Secretary;ActiveCheck.IsChecked=true;_editTransactionsCheck.IsChecked=true;SaveButton.Content="Create User";ResetButton.IsEnabled=false;ErrorText.Text="";}
}
