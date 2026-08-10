using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

internal sealed class JournalVoucherEditWindow : Window
{
    private readonly IAccountingService _service;
    private readonly AuthenticatedUser _user;
    private readonly OrganizationProfile _organization;
    private readonly JournalEntryDetail _original;
    private readonly DatePicker _date = new();
    private readonly TextBox _reference = new();
    private readonly TextBox _explanation = new();
    private readonly DataGrid _grid = new();
    private readonly ObservableCollection<JournalLineEdit> _lines = [];

    public JournalVoucherEditWindow(IAccountingService service, AuthenticatedUser user, OrganizationProfile organization, JournalEntryDetail detail)
    {
        _service=service;_user=user;_organization=organization;_original=detail;
        Title=$"Edit Journal Voucher {detail.Header.DocumentNumber}";Width=820;Height=620;WindowStartupLocation=WindowStartupLocation.CenterOwner;Background=new SolidColorBrush(Color.FromRgb(244,246,249));
        _date.SelectedDate=detail.Header.Date.ToDateTime(TimeOnly.MinValue);_reference.Text=detail.Header.Reference??"";_explanation.Text=detail.Header.Explanation;
        foreach(var x in detail.Lines)_lines.Add(new JournalLineEdit{AccountCode=x.AccountCode,Debit=x.Debit,Credit=x.Credit});
        Build();
        Loaded+=LoadAccounts;
    }

    private void Build()
    {
        var root=new Grid{Margin=new Thickness(24)};root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition());root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var header=new StackPanel();header.Children.Add(new TextBlock{Text=$"Edit Journal Voucher {_original.Header.DocumentNumber}",FontSize=24,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(23,50,77))});
        var fields=new WrapPanel{Margin=new Thickness(0,12,0,12)};fields.Children.Add(new TextBlock{Text="Date",VerticalAlignment=VerticalAlignment.Center});_date.Width=140;_date.Margin=new Thickness(7,0,14,0);fields.Children.Add(_date);fields.Children.Add(new TextBlock{Text="Reference",VerticalAlignment=VerticalAlignment.Center});_reference.Width=190;_reference.Margin=new Thickness(7,0,14,0);fields.Children.Add(_reference);fields.Children.Add(new TextBlock{Text="Explanation",VerticalAlignment=VerticalAlignment.Center});_explanation.Width=310;_explanation.Margin=new Thickness(7,0,0,0);fields.Children.Add(_explanation);header.Children.Add(fields);root.Children.Add(header);
        _grid.AutoGenerateColumns=false;_grid.CanUserAddRows=false;_grid.ItemsSource=_lines;
        var account=new DataGridComboBoxColumn{Header="Account",SelectedValueBinding=new Binding("AccountCode"),SelectedValuePath="Code",DisplayMemberPath="Display",Width=new DataGridLength(1,DataGridLengthUnitType.Star)};_grid.Columns.Add(account);
        _grid.Columns.Add(new DataGridTextColumn{Header="Debit",Binding=new Binding("Debit"){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged,StringFormat="N2"},Width=170});
        _grid.Columns.Add(new DataGridTextColumn{Header="Credit",Binding=new Binding("Credit"){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged,StringFormat="N2"},Width=170});
        Grid.SetRow(_grid,1);root.Children.Add(_grid);
        var actions=new Grid{Margin=new Thickness(0,14,0,0)};var lineActions=new StackPanel{Orientation=Orientation.Horizontal};var add=Button("Add Line",Brushes.SlateGray);add.Click+=(_,_)=>_lines.Add(new());var remove=Button("Remove Selected",Brushes.SlateGray);remove.Margin=new Thickness(8,3,0,3);remove.Click+=(_,_)=>{if(_grid.SelectedItem is JournalLineEdit x&&_lines.Count>2)_lines.Remove(x);};lineActions.Children.Add(add);lineActions.Children.Add(remove);actions.Children.Add(lineActions);
        var saveActions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var save=Button("Save",Brushes.SeaGreen);save.Click+=async(_,_)=>await SaveAsync(false);var savePrint=Button("Save and Print",Brushes.DarkSlateBlue);savePrint.Margin=new Thickness(8,3,0,3);savePrint.Click+=async(_,_)=>await SaveAsync(true);saveActions.Children.Add(save);saveActions.Children.Add(savePrint);actions.Children.Add(saveActions);Grid.SetRow(actions,2);root.Children.Add(actions);Content=root;
    }
    private async void LoadAccounts(object sender,RoutedEventArgs e){var accounts=(await _service.GetAccountsAsync(true)).Where(x=>x.IsActive).ToList();if(_grid.Columns[0] is DataGridComboBoxColumn c)c.ItemsSource=accounts;}
    private async Task SaveAsync(bool print)
    {
        try
        {
            _grid.CommitEdit(DataGridEditingUnit.Row,true);
            var date=_date.SelectedDate is{} d?DateOnly.FromDateTime(d):throw new InvalidOperationException("Date is required.");
            await _service.UpdateJournalVoucherAsync(_original.Header.Id,date,_reference.Text,_explanation.Text,_lines.Select(x=>new JournalLineInput(x.AccountCode??"",x.Debit,x.Credit)).ToList(),_user);
            var updated=await _service.GetJournalEntryAsync(_original.Header.Id);
            if(print)new PrintPreviewWindow(JournalVoucherDocument.Create(updated,_organization),$"Journal Voucher {updated.Header.DocumentNumber}"){Owner=this}.ShowDialog();
            AccountingDataChanged.Notify();DialogResult=true;
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Unable to edit Journal Voucher",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private static Button Button(string text,Brush background)=>new(){Content=text,MinWidth=115,Background=background,Foreground=Brushes.White};
}
