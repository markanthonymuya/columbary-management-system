using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

public sealed class JournalCorrectionPreviewWindow:Window
{
    private readonly IJournalCorrectionService _service;private readonly AuthenticatedUser _user;
    private readonly IReadOnlyList<JournalCorrectionItem> _items;
    public JournalCorrectionPreviewWindow(IJournalCorrectionService service,AuthenticatedUser user,IReadOnlyList<JournalCorrectionItem> items)
    {
        _service=service;_user=user;_items=items;Title="Review Proposed Accounting Corrections";Width=1420;Height=760;MinWidth=1050;MinHeight=580;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;Background=new SolidColorBrush(Color.FromRgb(244,247,250));
        var root=new Grid{Margin=new Thickness(20)};root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var heading=new StackPanel();heading.Children.Add(new TextBlock{Text="Generated Journal Corrections Require Review",FontSize=26,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(122,55,45))});
        heading.Children.Add(new TextBlock{Text=$"{items.Count} generated journal(s) differ from their current source transactions. Nothing has been changed yet. Review every row before applying.",Margin=new Thickness(0,5,0,12),TextWrapping=TextWrapping.Wrap});
        root.Children.Add(heading);
        var grid=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,ItemsSource=items,SelectionMode=DataGridSelectionMode.Single};
        Add("Date","Date",95);Add("Journal","JournalNumber",110);Add("Niche","NicheCode",85);Add("Source Document","SourceDocument",110);Add("Description","Description",1,star:true);
        Add("Amount","Amount",105,"N2");Add("Current DR","CurrentDebit",85);Add("Current CR","CurrentCredit",85);Add("Proposed DR","ProposedDebit",90);Add("Proposed CR","ProposedCredit",90);Add("Current Ref.","CurrentReference",110);Add("Proposed Ref.","ProposedReference",110);Add("Reason","Reason",230);
        Grid.SetRow(grid,1);root.Children.Add(grid);
        var footer=new Grid{Margin=new Thickness(0,12,0,0)};footer.ColumnDefinitions.Add(new ColumnDefinition());footer.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        footer.Children.Add(new TextBlock{Text="Cancel or close to postpone. This review will appear again on the next administrator login while discrepancies remain.",VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.DimGray,TextWrapping=TextWrapping.Wrap});
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};var cancel=new Button{Content="Review Later",Width=125,IsCancel=true};cancel.Click+=(_,_)=>Close();
        var apply=new Button{Content="Apply All Listed Corrections",MinWidth=210,Margin=new Thickness(8,3,0,3),Background=new SolidColorBrush(Color.FromRgb(38,115,77)),Foreground=Brushes.White};
        apply.Click+=Apply_Click;buttons.Children.Add(cancel);buttons.Children.Add(apply);Grid.SetColumn(buttons,1);footer.Children.Add(buttons);Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        void Add(string header,string path,double width,string? format=null,bool star=false)
        {
            var binding=new Binding(path);if(format is not null)binding.StringFormat=format;
            grid.Columns.Add(new DataGridTextColumn{Header=header,Binding=binding,Width=star?new DataGridLength(width,DataGridLengthUnitType.Star):new DataGridLength(width)});
        }
    }
    private async void Apply_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var answer=MessageBox.Show($"Apply all {_items.Count} listed corrections now?\n\nAn automatic safety copy of the database will be created first. This action will be recorded in the Audit Log.","Final confirmation",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No);
            if(answer!=MessageBoxResult.Yes)return;
            var result=await _service.ApplyAsync(_items,_user);
            MessageBox.Show($"{result.CorrectedCount} journal(s) corrected successfully.\n\nSafety copy:\n{result.SafetyCopyPath}","Corrections applied",MessageBoxButton.OK,MessageBoxImage.Information);
            DialogResult=true;
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Unable to apply corrections",MessageBoxButton.OK,MessageBoxImage.Error);}
    }
}
