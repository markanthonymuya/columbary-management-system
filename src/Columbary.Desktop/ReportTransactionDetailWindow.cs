using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Columbary.Application;

namespace Columbary.Desktop;

public sealed class ReportTransactionDetailWindow : Window
{
    public ReportTransactionDetailWindow(string title, string context, IReadOnlyList<JournalTransactionLine> lines)
    {
        Title = title; Width = 1050; Height = 620; MinWidth = 780; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(new TextBlock { Text = title, FontSize = 23, FontWeight = FontWeights.SemiBold, Foreground = System.Windows.Media.Brushes.DarkSlateBlue });
        var note = new TextBlock { Text = context, Margin = new Thickness(0,6,0,12), TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.DimGray };
        Grid.SetRow(note,1); grid.Children.Add(note);
        var table = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, ItemsSource = lines };
        Add("Date","Date",100); Add("Document","DocumentNumber",115); Add("Source","Source",125);
        Add("Reference","Reference",130); Add("Explanation","Explanation",1,true); Add("Account","AccountCode",75);
        Add("Debit","DebitDisplay",105); Add("Credit","CreditDisplay",105); Add("Prepared by","PreparedBy",140);
        Grid.SetRow(table,2); grid.Children.Add(table);
        var close = new Button { Content = "Close", Width = 100, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,12,0,0) };
        close.Click += (_,_) => Close(); Grid.SetRow(close,3); grid.Children.Add(close);
        Content = grid;
        void Add(string header,string path,double width,bool star=false) => table.Columns.Add(new DataGridTextColumn
        {
            Header=header, Binding=new Binding(path),
            Width=star ? new DataGridLength(width,DataGridLengthUnitType.Star) : new DataGridLength(width)
        });
    }
}
