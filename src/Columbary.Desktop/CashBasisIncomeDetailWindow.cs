using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

internal sealed class CashBasisIncomeDetailWindow:Window
{
    public CashBasisIncomeDetailWindow(CashBasisIncomeRow account,DateOnly beginning,DateOnly ending,IReadOnlyList<CashBasisIncomeDetail> details)
    {
        Title=$"Cash-Basis Income Details - {account.AccountCode}";Width=1120;Height=650;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(18)};root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition());
        var heading=new StackPanel{Margin=new Thickness(0,0,0,12)};heading.Children.Add(new TextBlock{Text=$"{account.AccountCode} - {account.AccountName}",FontSize=23,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(23,50,77))});heading.Children.Add(new TextBlock{Text=$"{beginning:MMMM d, yyyy} to {ending:MMMM d, yyyy}    {details.Count:N0} collection(s)    Verified total: ₱{details.Sum(x=>x.Amount):N2}",FontSize=15,Foreground=Brushes.DimGray});root.Children.Add(heading);
        var grid=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,ItemsSource=details};
        void Add(string header,string path,DataGridLength width)=>grid.Columns.Add(new DataGridTextColumn{Header=header,Binding=new Binding(path),Width=width});
        Add("Date","Date",95);Add("Receipt No.","ReceiptNumber",105);Add("Niche","NicheCode",85);Add("Donor","DonorName",190);Add("Original Code","SourceAccountCode",95);Add("Original Account","SourceAccountName",190);Add("Description","Description",new DataGridLength(1,DataGridLengthUnitType.Star));Add("Amount","AmountDisplay",120);
        Grid.SetRow(grid,1);root.Children.Add(grid);Content=root;
    }
}
