using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Columbary.Desktop;

internal sealed class RcbnCheckVoucherWindow:Window
{
    private readonly TextBox _number=new(),_amount=new(),_check=new(),_bank=new(),_particulars=new();
    private readonly DatePicker _date=new();
    public string DocumentNumber=>_number.Text.Trim();
    public DateOnly VoucherDate=>DateOnly.FromDateTime(_date.SelectedDate??DateTime.Today);
    public decimal Amount=>decimal.Parse(_amount.Text,NumberStyles.Number,CultureInfo.CurrentCulture);
    public string? CheckNumber=>string.IsNullOrWhiteSpace(_check.Text)?null:_check.Text.Trim();
    public string? BankName=>string.IsNullOrWhiteSpace(_bank.Text)?null:_bank.Text.Trim();
    public string Particulars=>_particulars.Text.Trim();
    public bool PrintRequested{get;private set;}
    public RcbnCheckVoucherWindow(string number,DateOnly date,decimal amount,DateOnly month)
    {
        Title="Make Check Voucher – RCBN";Width=570;SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.CenterOwner;ResizeMode=ResizeMode.NoResize;
        var root=new StackPanel{Margin=new Thickness(22)};
        root.Children.Add(new TextBlock{Text="Roman Catholic Bishop of Novaliches, Inc.",FontSize=20,FontWeight=FontWeights.Bold,Foreground=Brushes.DarkSlateBlue,Margin=new Thickness(0,0,0,14)});
        void Field(string label,Control control){root.Children.Add(new TextBlock{Text=label,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,3)});control.MinHeight=31;root.Children.Add(control);}
        _number.Text=number;_date.SelectedDate=date.ToDateTime(TimeOnly.MinValue);_amount.Text=amount.ToString("N2");_particulars.Text=$"Income Tax to RCBN for {month:MMMM yyyy}";
        Field("Voucher number",_number);Field("Voucher / check date",_date);Field("Amount",_amount);Field("Check number",_check);Field("Bank name",_bank);Field("Particulars",_particulars);
        root.Children.Add(new TextBlock{Text="Account: 5250 – 30% Due to RCBN\nCredit: 1020 – Cash-in-Bank",Margin=new Thickness(0,12,0,8),Foreground=Brushes.DimGray});
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var close=new Button{Content="Close",MinWidth=90,Margin=new Thickness(0,8,8,0)};close.Click+=(_,_)=>DialogResult=false;
        var save=new Button{Content="Save",MinWidth=90,Margin=new Thickness(0,8,8,0),Background=Brushes.SteelBlue,Foreground=Brushes.White};save.Click+=Save;
        var print=new Button{Content="Save and Print",MinWidth=135,Margin=new Thickness(0,8,0,0),Background=Brushes.DarkSlateBlue,Foreground=Brushes.White,Tag="print"};print.Click+=Save;
        actions.Children.Add(close);actions.Children.Add(save);actions.Children.Add(print);root.Children.Add(actions);Content=root;
    }
    private void Save(object sender,RoutedEventArgs e)
    {
        if(string.IsNullOrWhiteSpace(DocumentNumber)||_date.SelectedDate is null||!decimal.TryParse(_amount.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var amount)||amount<=0||string.IsNullOrWhiteSpace(Particulars))
        {MessageBox.Show("Enter a voucher number, date, positive amount, and particulars.","Incomplete check voucher",MessageBoxButton.OK,MessageBoxImage.Warning);return;}
        PrintRequested=sender is FrameworkElement{Tag:"print"};DialogResult=true;
    }
}
