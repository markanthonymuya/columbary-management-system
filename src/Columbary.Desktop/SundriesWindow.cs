using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

internal sealed class SundriesWindow:Window
{
    public SundriesWindow(string title,IReadOnlyList<SundrySubtotal> rows)
    {
        Title=title;Width=670;Height=520;WindowStartupLocation=WindowStartupLocation.CenterOwner;var root=new Grid{Margin=new Thickness(18)};root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        root.Children.Add(new TextBlock{Text=title,FontSize=23,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(23,50,77)),Margin=new Thickness(0,0,0,12)});
        var grid=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,ItemsSource=rows};grid.Columns.Add(new DataGridTextColumn{Header="Account Code",Binding=new Binding("AccountCode"),Width=120});grid.Columns.Add(new DataGridTextColumn{Header="Account Name",Binding=new Binding("AccountName"),Width=new DataGridLength(1,DataGridLengthUnitType.Star)});grid.Columns.Add(new DataGridTextColumn{Header="Subtotal",Binding=new Binding("AmountDisplay"),Width=145});Grid.SetRow(grid,1);root.Children.Add(grid);
        var total=new TextBlock{Text=$"TOTAL: ₱{rows.Sum(x=>x.Amount):N2}",FontSize=17,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};Grid.SetRow(total,2);root.Children.Add(total);Content=root;
    }
}
