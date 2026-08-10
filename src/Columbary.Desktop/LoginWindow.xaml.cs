using System.Windows;
using System.Windows.Input;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class LoginWindow : Window
{
    private readonly IUserAccountService _accounts;
    public AuthenticatedUser? AuthenticatedUser{get;private set;}
    public LoginWindow(IUserAccountService accounts){_accounts=accounts;InitializeComponent();Loaded+=(_,_)=>UsernameBox.Focus();}

    private async void GoogleSignIn_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            SetBusy(true,"Waiting for verified Google sign-in in your browser…");
            var result=await _accounts.SignInWithGoogleAsync();
            AuthenticatedUser=result.User;
            NativeWindowActivation.BringToFront(this);
            DialogResult=true;
        }
        catch(Exception ex){ErrorText.Text=ex.Message;}
        finally{SetBusy(false,null);}
    }

    private async void SignIn_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            SetBusy(true,null);var result=await _accounts.SignInAsync(UsernameBox.Text,PasswordBox.Password);
            if(result is null){ErrorText.Text="Login failed: the username or password is incorrect, or this account is inactive.";return;}
            if(result.MustChangePassword){var change=new PasswordChangeWindow(_accounts,result.User.UserId){Owner=this};if(change.ShowDialog()!=true)return;}
            AuthenticatedUser=result.User;DialogResult=true;
        }
        catch(Exception ex){ErrorText.Text=ex.Message;}
        finally{SetBusy(false,null);}
    }

    private void SetBusy(bool busy,string? message){GoogleSignInButton.IsEnabled=!busy;LocalSignInButton.IsEnabled=!busy;UsernameBox.IsEnabled=!busy;PasswordBox.IsEnabled=!busy;if(message is not null||busy)ErrorText.Text=message??"";}
    private void Password_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter)SignIn_Click(sender,new RoutedEventArgs());}
}
